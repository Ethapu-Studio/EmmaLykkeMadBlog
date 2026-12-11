using System.Text.Json;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public sealed class AdminGalleryForm
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public string Version { get; set; } = "";
    public List<Item> Images { get; set; } = [];

    public sealed class Item
    {
        public int Id { get; set; }
        public string Key { get; set; } = "";
        public string ImageAlt { get; set; } = "";

        // Null means that no new crop was requested.
        public ImageCrop? Crop { get; set; }
    }

    public static string Serialize(string version, IReadOnlyList<RecipeImageResponse> images) =>
        JsonSerializer.Serialize(new AdminGalleryForm
        {
            Version = version,
            Images = images.Select(i => new Item
            {
                Id = i.Id,
                ImageAlt = i.ImageAlt
            }).ToList()
        }, JsonOptions);

    public static AdminGalleryForm Read(
        HttpContext? http, Dictionary<string, string[]> errors)
    {
        try
        {
            var form = http?.Request.Form;
            var raw = form?["GalleryManifest"].ToString();

            if (string.IsNullOrWhiteSpace(raw) || raw.Length > 16000)
                throw new JsonException();

            var gallery = JsonSerializer.Deserialize<AdminGalleryForm>(raw, JsonOptions);

            if (gallery is null || gallery.Images is null ||
                gallery.Images.Count > RecipeImageSpec.MaxImages)
                throw new JsonException();

            var ids = new HashSet<int>();
            var keys = new HashSet<string>();

            foreach (var item in gallery.Images)
            {
                if (item is null || item.Id < 0 ||
                    string.IsNullOrWhiteSpace(item.ImageAlt) ||
                    item.ImageAlt.Trim().Length > 200 ||
                    item.ImageAlt.Any(char.IsControl))
                    throw new JsonException();

                // New images must include a valid crop.
                // Existing images can remain unchanged.
                if ((item.Id == 0 && item.Crop is null) ||
                    (item.Crop is { } crop && !crop.IsValid()))
                {
                    errors["Image"] = ["invalid_crop"];
                    return gallery;
                }

                if (item.Id > 0)
                {
                    if (!ids.Add(item.Id))
                        throw new JsonException();

                    continue;
                }

                if (!Guid.TryParse(item.Key, out _) || !keys.Add(item.Key))
                    throw new JsonException();

                var file = form!.Files.GetFile("gallery-" + item.Key);

                if (file is null || file.Length == 0)
                    throw new JsonException();

                if (file.Length > RecipeImageSpec.MaxUploadBytes)
                {
                    errors["Image"] = ["too_large"];
                    return gallery;
                }
            }

            return gallery;
        }
        catch (JsonException)
        {
            errors["Image"] = ["invalid_gallery"];
            return new AdminGalleryForm();
        }
    }

    public async Task<string?> SaveAsync(
        IAdminRecipeApiClient api, string token, string slug,
        HttpContext? http, bool creating, CancellationToken ct)
    {
        if (Images.Any(i =>
            (i.Id == 0 && i.Crop is null) ||
            (i.Crop is { } crop && !crop.IsValid())))
        {
            return "invalid_crop";
        }

        var result = await api.GetRecipeAsync(token, slug, ct);
        if (result.Status != ApiStatus.Ok || result.Value is null)
            return "unavailable";

        var existing = result.Value.Images;
        var version = result.Value.GalleryVersion;

        if (!creating && Version != version)
            return "gallery_changed";

        var existingIds = existing.Select(i => i.Id).ToHashSet();

        if (Images.Any(i => i.Id > 0 && !existingIds.Contains(i.Id)))
            return "invalid_gallery";

        var newCount = Images.Count(i => i.Id == 0);

        // Never delete an existing image to make room for an upload
        // that might subsequently fail.
        if (existing.Count + newCount > RecipeImageSpec.MaxImages)
            return "gallery_capacity";

        // Apply requested crops to existing photographs.
        // Each successful operation returns a new
        // gallery version for the next operation.
        foreach (var item in Images.Where(
            i => i.Id > 0 && i.Crop is not null))
        {
            var recropped = await api.RecropImageAsync(
                token,
                slug,
                item.Id,
                new RecipeImageCropRequest(
                    version,
                    item.Crop),
                ct);

            if (recropped.Status != ApiStatus.Ok ||
                recropped.Value is null)
            {
                return recropped.Errors is not null &&
                    recropped.Errors.TryGetValue(
                        "Image", out var codes) &&
                    codes.Length > 0
                        ? codes[0]
                        : recropped.Status == ApiStatus.NotFound
                            ? "source_unavailable"
                            : "unavailable";
            }

            version = recropped.Value.Version;
        }

        foreach (var item in Images.Where(i => i.Id == 0))
        {
            var file = http!.Request.Form.Files.GetFile("gallery-" + item.Key)!;
            await using var stream = file.OpenReadStream();

            // Always retain the complete source photograph.
            if (item.Crop is not { } crop)
                return "invalid_crop";

            var uploaded =
                await api.AppendCroppedImageAsync(
                    token,
                    slug,
                    item.ImageAlt.Trim(),
                    version,
                    stream,
                    crop,
                    ct);

            if (uploaded.Status != ApiStatus.Ok || uploaded.Value is null)
                return uploaded.Errors is not null &&
                    uploaded.Errors.TryGetValue("Image", out var codes) &&
                    codes.Length > 0 ? codes[0] : "unavailable";

            var added = uploaded.Value.Images
                .SingleOrDefault(i => !existingIds.Contains(i.Id));

            if (added is null) return "unavailable";

            item.Id = added.Id;
            existingIds.Add(added.Id);
            version = uploaded.Value.Version;
        }

        var update = new RecipeGalleryUpdateRequest
        {
            Version = version,
            Images = Images.Select(i =>
                new RecipeGalleryItemRequest(i.Id, i.ImageAlt.Trim())).ToList()
        };

        if (newCount == 0 &&
            existing.Select(i => new RecipeGalleryItemRequest(i.Id, i.ImageAlt))
                .SequenceEqual(update.Images))
            return null;

        var saved = await api.UpdateGalleryAsync(token, slug, update, ct);

        return saved.Status == ApiStatus.Ok ? null :
            saved.Errors is not null &&
            saved.Errors.TryGetValue("Image", out var errors) &&
            errors.Length > 0 ? errors[0] : "unavailable";
    }
}
