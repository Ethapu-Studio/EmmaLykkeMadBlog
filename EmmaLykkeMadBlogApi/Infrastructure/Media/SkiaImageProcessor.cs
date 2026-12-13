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

    private const int SourceQuality = 95;

    private const int MaxWebpDimension =
        ImageCropSpec.MaxWebpDimension;

    private const long MaxStoredSourceBytes =
        ImageCropSpec.MaxStoredSourceBytes;

    public async Task<SourceImageProcessResult> ProcessSourceAsync(
        byte[] bytes, CancellationToken ct)
    {
        if (bytes is null || bytes.Length == 0)
            return SourceImageProcessResult.Failed("invalid_image");

        if (bytes.LongLength > ImageCropSpec.MaxUploadBytes)
            return SourceImageProcessResult.Failed("too_large");

        await Gate.WaitAsync(ct);

        try
        {
            return await Task.Run(
                () => ProcessSource(bytes, ct), ct);
        }
        finally
        {
            Gate.Release();
        }
    }

    private SourceImageProcessResult ProcessSource(
        byte[] bytes, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();

            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);

            if (codec is null)
                return SourceImageProcessResult.Failed(
                    "invalid_image");

            if (codec.EncodedFormat is not
                (SKEncodedImageFormat.Jpeg or
                 SKEncodedImageFormat.Png or
                 SKEncodedImageFormat.Webp) ||
                codec.FrameCount > 1)
            {
                return SourceImageProcessResult.Failed(
                    "invalid_image");
            }

            var rawWidth = codec.Info.Width;
            var rawHeight = codec.Info.Height;

            if (rawWidth <= 0 ||
                rawHeight <= 0 ||
                (long)rawWidth * rawHeight >
                    ImageCropSpec.MaxSourcePixels)
            {
                return SourceImageProcessResult.Failed(
                    "image_too_large");
            }

            var origin = codec.EncodedOrigin;

            var sideways = origin is
                SKEncodedOrigin.LeftTop or
                SKEncodedOrigin.RightTop or
                SKEncodedOrigin.RightBottom or
                SKEncodedOrigin.LeftBottom;

            var width = sideways ? rawHeight : rawWidth;
            var height = sideways ? rawWidth : rawHeight;

            // Do not silently crop or reduce the source
            // resolution to fit the WebP format.
            if (width > MaxWebpDimension ||
                height > MaxWebpDimension)
            {
                return SourceImageProcessResult.Failed(
                    "image_too_large");
            }

            ct.ThrowIfCancellationRequested();

            var decodeInfo = new SKImageInfo(
                rawWidth,
                rawHeight,
                SKColorType.Rgba8888,
                SKAlphaType.Premul);

            using var bitmap = new SKBitmap(decodeInfo);

            var decodeResult = codec.GetPixels(
                decodeInfo,
                bitmap.GetPixels());

            if (decodeResult != SKCodecResult.Success)
                return SourceImageProcessResult.Failed(
                    "invalid_image");

            ct.ThrowIfCancellationRequested();

            using var source = SKImage.FromBitmap(bitmap);

            if (source is null)
                return SourceImageProcessResult.Failed(
                    "invalid_image");

            using var surface = SKSurface.Create(
                new SKImageInfo(
                    width,
                    height,
                    SKColorType.Rgba8888,
                    SKAlphaType.Opaque));

            if (surface is null)
                return SourceImageProcessResult.Failed(
                    "invalid_image");

            var canvas = surface.Canvas;

            // Match the existing image processor's
            // treatment of transparent PNG images.
            canvas.Clear(SKColors.White);

            ApplyOrientation(
                canvas, origin, rawWidth, rawHeight);

            canvas.DrawImage(
                source, 0, 0, Sampling, null);

            ct.ThrowIfCancellationRequested();

            using var fullFrame = surface.Snapshot();

            using var encoded = fullFrame.Encode(
                SKEncodedImageFormat.Webp,
                SourceQuality);

            if (encoded is null || encoded.Size <= 0)
                return SourceImageProcessResult.Failed(
                    "invalid_image");

            if (encoded.Size > MaxStoredSourceBytes)
                return SourceImageProcessResult.Failed(
                    "image_too_large");

            ct.ThrowIfCancellationRequested();

            return new SourceImageProcessResult(
                encoded.ToArray(),
                width,
                height,
                null);
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                "Source image processing failed: {Error}",
                ex.GetType().Name);

            return SourceImageProcessResult.Failed(
                "invalid_image");
        }
    }

    public Task<CroppedImageProcessResult> ProcessCropAsync(
        byte[] sourceBytes,
        ImageCrop crop,
        bool portrait,
        CancellationToken ct) =>
        ProcessCropAsync(
            sourceBytes,
            crop,
            portrait
                ? OwnerPortraitSpec.CropFormat
                : RecipeImageSpec.CropFormat,
            includeThumbnail: !portrait,
            ct: ct);

    public async Task<CroppedImageProcessResult> ProcessCropAsync(
        byte[] sourceBytes,
        ImageCrop crop,
        ImageCropFormat format,
        bool includeThumbnail,
        CancellationToken ct)
    {
        if (!ImageCropSpec.IsSupported(format))
        {
            return CroppedImageProcessResult.Failed(
                "invalid_crop");
        }

        var dimensions =
            ImageCropSpec.GetDimensions(format);

        if (sourceBytes is null ||
            sourceBytes.Length == 0)
        {
            return CroppedImageProcessResult.Failed(
                "invalid_image");
        }

        if (sourceBytes.LongLength > MaxStoredSourceBytes)
        {
            return CroppedImageProcessResult.Failed(
                "image_too_large");
        }

        if (crop is null || !crop.IsValid())
        {
            return CroppedImageProcessResult.Failed(
                "invalid_crop");
        }

        await Gate.WaitAsync(ct);

        try
        {
            return await Task.Run(
                () => ProcessCrop(
                    sourceBytes,
                    crop,
                    dimensions,
                    includeThumbnail,
                    ct),
                ct);
        }
        finally
        {
            Gate.Release();
        }
    }

    private CroppedImageProcessResult ProcessCrop(
        byte[] sourceBytes,
        ImageCrop crop,
        ImageCropDimensions dimensions,
        bool includeThumbnail,
        CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();

            using var data = SKData.CreateCopy(sourceBytes);
            using var codec = SKCodec.Create(data);

            // Retained sources are always upright,
            // metadata-free WebP still images.
            if (codec is null ||
                codec.EncodedFormat !=
                    SKEncodedImageFormat.Webp ||
                codec.EncodedOrigin !=
                    SKEncodedOrigin.TopLeft ||
                codec.FrameCount > 1)
            {
                return CroppedImageProcessResult.Failed(
                    "invalid_image");
            }

            var sourceWidth = codec.Info.Width;
            var sourceHeight = codec.Info.Height;

            if (!ImageCropSpec.ValidSourceDimensions(
                sourceWidth,
                sourceHeight))
            {
                return CroppedImageProcessResult.Failed(
                    "image_too_large");
            }

            var outputWidth = dimensions.Width;
            var outputHeight = dimensions.Height;

            if (!crop.FitsSource(
                sourceWidth,
                sourceHeight,
                outputWidth,
                outputHeight))
            {
                return CroppedImageProcessResult.Failed(
                    "invalid_crop");
            }

            var scale = Math.Max(
                outputWidth / (double)sourceWidth,
                outputHeight / (double)sourceHeight
            ) * crop.Zoom;

            var cropWidth = Math.Min(
                sourceWidth,
                outputWidth / scale);

            var cropHeight = Math.Min(
                sourceHeight,
                outputHeight / scale);

            // Clamp only floating-point rounding at
            // already validated image boundaries.
            var left = Math.Clamp(
                crop.CenterX * sourceWidth -
                    cropWidth / 2.0,
                0.0,
                sourceWidth - cropWidth);

            var top = Math.Clamp(
                crop.CenterY * sourceHeight -
                    cropHeight / 2.0,
                0.0,
                sourceHeight - cropHeight);

            ct.ThrowIfCancellationRequested();

            var decodeInfo = new SKImageInfo(
                sourceWidth,
                sourceHeight,
                SKColorType.Rgba8888,
                SKAlphaType.Premul);

            using var bitmap = new SKBitmap(decodeInfo);

            if (bitmap.GetPixels() == IntPtr.Zero)
            {
                return CroppedImageProcessResult.Failed(
                    "invalid_image");
            }

            var decodeResult = codec.GetPixels(
                decodeInfo,
                bitmap.GetPixels());

            if (decodeResult != SKCodecResult.Success)
            {
                return CroppedImageProcessResult.Failed(
                    "invalid_image");
            }

            ct.ThrowIfCancellationRequested();

            using var source = SKImage.FromBitmap(bitmap);

            if (source is null)
            {
                return CroppedImageProcessResult.Failed(
                    "invalid_image");
            }

            using var surface = SKSurface.Create(
                new SKImageInfo(
                    outputWidth,
                    outputHeight,
                    SKColorType.Rgba8888,
                    SKAlphaType.Opaque));

            if (surface is null)
            {
                return CroppedImageProcessResult.Failed(
                    "invalid_image");
            }

            var canvas = surface.Canvas;

            canvas.Clear(SKColors.White);

            canvas.Scale(
                (float)(outputWidth / cropWidth),
                (float)(outputHeight / cropHeight));

            canvas.Translate(
                -(float)left,
                -(float)top);

            canvas.DrawImage(
                source, 0, 0, Sampling, null);

            using var mainImage = surface.Snapshot();

            ct.ThrowIfCancellationRequested();

            using var mainData = mainImage.Encode(
                SKEncodedImageFormat.Webp,
                MainQuality);

            if (mainData is null ||
                mainData.Size <= 0)
            {
                return CroppedImageProcessResult.Failed(
                    "invalid_image");
            }

            if (!includeThumbnail)
            {
                ct.ThrowIfCancellationRequested();

                return new CroppedImageProcessResult(
                    mainData.ToArray(),
                    null,
                    null);
            }

            // The thumbnail uses exactly the same
            // composition as the public main image.
            using var thumbImage = DrawThumb(
                mainImage,
                dimensions);

            using var thumbData = thumbImage.Encode(
                SKEncodedImageFormat.Webp,
                ThumbQuality);

            if (thumbData is null ||
                thumbData.Size <= 0)
            {
                return CroppedImageProcessResult.Failed(
                    "invalid_image");
            }

            ct.ThrowIfCancellationRequested();

            return new CroppedImageProcessResult(
                mainData.ToArray(),
                thumbData.ToArray(),
                null);
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                "Image cropping failed: {Error}",
                ex.GetType().Name);

            return CroppedImageProcessResult.Failed(
                "invalid_image");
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

    private static SKImage DrawThumb(SKImage mainImage) =>
        DrawThumb(
            mainImage,
            ImageCropSpec.GetDimensions(
                RecipeImageSpec.CropFormat));

    private static SKImage DrawThumb(
        SKImage mainImage,
        ImageCropDimensions dimensions)
    {
        // Only approved output specifications reach
        // this method. The main and thumbnail images
        // must always have matching aspect ratios.
        if (mainImage.Width != dimensions.Width ||
            mainImage.Height != dimensions.Height ||
            dimensions.ThumbnailWidth <= 0 ||
            dimensions.ThumbnailHeight <= 0 ||
            (long)dimensions.Width *
                dimensions.ThumbnailHeight !=
            (long)dimensions.Height *
                dimensions.ThumbnailWidth)
        {
            throw new InvalidOperationException(
                "Invalid thumbnail dimensions.");
        }

        using var surface = SKSurface.Create(
            new SKImageInfo(
                dimensions.ThumbnailWidth,
                dimensions.ThumbnailHeight,
                SKColorType.Rgba8888,
                SKAlphaType.Opaque));

        if (surface is null)
        {
            throw new InvalidOperationException(
                "Could not create thumbnail surface.");
        }

        var canvas = surface.Canvas;

        // Uniform scaling preserves the exact crop
        // composition without distortion.
        var scale =
            dimensions.ThumbnailWidth /
            (float)dimensions.Width;

        canvas.Scale(scale, scale);

        canvas.DrawImage(
            mainImage,
            0,
            0,
            Sampling,
            null);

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
