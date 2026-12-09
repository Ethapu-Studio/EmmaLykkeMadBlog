using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using SkiaSharp;

namespace EmmaLykkeMadBlog.Infrastructure.Media;

// Every upload is decoded, cropped to 4:3, scaled to the standard size and encoded again as WebP.
// The result is a new image made from pixels only: metadata (like the photographer's location) and anything
// hidden in the original file are gone. The real format is read from the file's own bytes, never from its name.
public class SkiaImageProcessor(ILogger<SkiaImageProcessor> logger) : IImageProcessor
{
    private const int MainQuality = 82;
    private const int ThumbQuality = 78;

    // One image at a time: decoding a large photo needs a lot of memory.
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public async Task<ImageProcessResult> ProcessAsync(byte[] bytes, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            return await Task.Run(() => Process(bytes), ct);
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<byte[]?> ProcessPortraitAsync(
        byte[] bytes, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);

        try
        {
            return await Task.Run(
                () => ProcessPortrait(bytes), ct);
        }
        finally
        {
            Gate.Release();
        }
    }

    private byte[]? ProcessPortrait(byte[] bytes)
    {
        try
        {
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);

            if (codec is null)
                return null;

            if (codec.EncodedFormat is not
                (SKEncodedImageFormat.Jpeg or
                 SKEncodedImageFormat.Png or
                 SKEncodedImageFormat.Webp))
                return null;

            if (codec.FrameCount > 1 ||
                codec.EncodedOrigin != SKEncodedOrigin.TopLeft)
                return null;

            // The browser's cropping tool always produces
            // exactly these dimensions.
            if (codec.Info.Width != OwnerPortraitSpec.Width ||
                codec.Info.Height != OwnerPortraitSpec.Height)
                return null;

            using var bitmap = SKBitmap.Decode(codec);

            if (bitmap is null)
                return null;

            using var source = SKImage.FromBitmap(bitmap);

            using var surface = SKSurface.Create(
                new SKImageInfo(
                    OwnerPortraitSpec.Width,
                    OwnerPortraitSpec.Height,
                    SKColorType.Rgba8888,
                    SKAlphaType.Opaque));

            surface.Canvas.Clear(SKColors.White);
            surface.Canvas.DrawImage(
                source, 0, 0, Sampling, null);

            using var portrait = surface.Snapshot();

            using var encoded = portrait.Encode(
                SKEncodedImageFormat.Webp, MainQuality);

            return encoded?.ToArray();
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                "Portrait processing failed: {Error}",
                ex.GetType().Name);

            return null;
        }
    }

    private ImageProcessResult Process(byte[] bytes)
    {
        try
        {
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);
            if (codec is null) return ImageProcessResult.Failed("invalid_image");

            // Only plain JPEG, PNG and WebP stills.
            if (codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)
                || codec.FrameCount > 1)
                return ImageProcessResult.Failed("invalid_image");

            // Sizes are checked from the file's header, before the picture itself is decoded.
            var origin = codec.EncodedOrigin;
            var sideways = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
                or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

            var rawWidth = codec.Info.Width;
            var rawHeight = codec.Info.Height;
            var width = sideways ? rawHeight : rawWidth;
            var height = sideways ? rawWidth : rawHeight;

            var crop = CropFor(width, height);
            var problem = Check(width, height, crop);
            if (problem is not null) return ImageProcessResult.Failed(problem);

            using var bitmap = SKBitmap.Decode(codec);
            if (bitmap is null) return ImageProcessResult.Failed("invalid_image");

            using var source = SKImage.FromBitmap(bitmap);
            using var mainImage = DrawMain(source, origin, rawWidth, rawHeight, crop);
            using var thumbImage = DrawThumb(mainImage);

            using var mainData = mainImage.Encode(SKEncodedImageFormat.Webp, MainQuality);
            using var thumbData = thumbImage.Encode(SKEncodedImageFormat.Webp, ThumbQuality);
            if (mainData is null || thumbData is null) return ImageProcessResult.Failed("invalid_image");

            return new ImageProcessResult(mainData.ToArray(), thumbData.ToArray(), null);
        }
        catch (Exception ex)
        {
            // A broken or hostile file must never take anything down. Only the error type is logged.
            logger.LogWarning("Image processing failed: {Error}", ex.GetType().Name);
            return ImageProcessResult.Failed("invalid_image");
        }
    }

    private static string? Check(int width, int height, SKRect crop)
    {
        if (width <= 0 || height <= 0 ||
            (long)width * height > RecipeImageSpec.MaxSourcePixels)
            return "image_too_large";

        if (crop.Width <= 0 || crop.Height <= 0)
            return "invalid_image";

        return null;
    }

    // The 4:3 part in the middle of the picture, in the picture's own upright pixels.
    private static SKRect CropFor(int width, int height)
    {
        var target = RecipeImageSpec.MainWidth / (double)RecipeImageSpec.MainHeight;

        double cropWidth = width;
        double cropHeight = height;

        if (width / (double)height > target) cropWidth = Math.Round(height * target);  // too wide: cut the sides
        else cropHeight = Math.Round(width / target);                                   // too tall: cut top and bottom

        return SKRect.Create(
            (float)((width - cropWidth) / 2), (float)((height - cropHeight) / 2),
            (float)cropWidth, (float)cropHeight);
    }

    private static SKImage DrawMain(SKImage source, SKEncodedOrigin origin, int rawWidth, int rawHeight, SKRect crop)
    {
        using var surface = SKSurface.Create(new SKImageInfo(
            RecipeImageSpec.MainWidth, RecipeImageSpec.MainHeight, SKColorType.Rgba8888, SKAlphaType.Opaque));
        var canvas = surface.Canvas;

        canvas.Clear(SKColors.White); // a transparent PNG ends up on white

        // The last transform called is applied to the picture first: turn it upright, move the crop to the
        // corner, then scale the crop to the standard size.
        var scale = RecipeImageSpec.MainWidth / crop.Width;
        canvas.Scale(scale, scale);
        canvas.Translate(-crop.Left, -crop.Top);
        ApplyOrientation(canvas, origin, rawWidth, rawHeight);

        canvas.DrawImage(source, 0, 0, Sampling, null);
        return surface.Snapshot();
    }

    private static SKImage DrawThumb(SKImage mainImage)
    {
        using var surface = SKSurface.Create(new SKImageInfo(
            RecipeImageSpec.ThumbWidth, RecipeImageSpec.ThumbHeight, SKColorType.Rgba8888, SKAlphaType.Opaque));
        var canvas = surface.Canvas;

        var scale = RecipeImageSpec.ThumbWidth / (float)RecipeImageSpec.MainWidth;
        canvas.Scale(scale, scale);
        canvas.DrawImage(mainImage, 0, 0, Sampling, null);

        return surface.Snapshot();
    }

    // Phone photos are often stored sideways with a note saying how to turn them. This turns them upright.
    private static void ApplyOrientation(SKCanvas canvas, SKEncodedOrigin origin, int width, int height)
    {
        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Translate(width, 0);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.Translate(width, height);
                canvas.Scale(-1, -1);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Translate(0, height);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.Scale(1, -1);
                canvas.RotateDegrees(-90);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(height, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(height, width);
                canvas.Scale(1, -1);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, width);
                canvas.RotateDegrees(-90);
                break;
        }
    }
}