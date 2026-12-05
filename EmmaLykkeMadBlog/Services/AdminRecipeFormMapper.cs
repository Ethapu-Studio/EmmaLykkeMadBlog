using System.Globalization;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Http;

namespace EmmaLykkeMadBlog.Services;

// Turns the form (text) into the API request. Danish numbers like "1,5" are read here, on the server.
// Rows keep their place (empty ones included), so the API's error keys point at the right row.
public static class AdminRecipeFormMapper
{
    public static AdminRecipeSaveRequest ToRequest(AdminRecipeForm form, Dictionary<string, string[]> errors) => new()
    {
        Title = form.Title ?? "",
        ShortDescription = form.ShortDescription ?? "",
        Introduction = form.Introduction,
        CategorySlug = form.CategorySlug ?? "",
        PrepMinutes = ParseWhole(form.PrepMinutes, "PrepMinutes", errors, required: false),
        CookMinutes = ParseWhole(form.CookMinutes, "CookMinutes", errors, required: false),
        Servings = ParseWhole(form.Servings, "Servings", errors, required: true),
        Calories = ParseDecimal(form.Calories, "Calories", errors),
        ProteinG = ParseDecimal(form.ProteinG, "ProteinG", errors),
        CarbsG = ParseDecimal(form.CarbsG, "CarbsG", errors),
        FatG = ParseDecimal(form.FatG, "FatG", errors),
        FiberG = ParseDecimal(form.FiberG, "FiberG", errors),
        SugarG = ParseDecimal(form.SugarG, "SugarG", errors),
        SaltG = ParseDecimal(form.SaltG, "SaltG", errors),
        SaturatedFatG = ParseDecimal(form.SaturatedFatG, "SaturatedFatG", errors),
        IsPublished = form.IsPublished,
        IsFavorite = form.IsFavorite,
        ImageAlt = form.ImageAlt,
        Ingredients = form.Ingredients.Select((row, index) => new AdminRecipeIngredientRequest
        {
            Name = row.Name ?? "",
            Amount = ParseDecimal(row.Amount, $"Ingredients[{index}].Amount", errors),
            Unit = string.IsNullOrWhiteSpace(row.Unit) ? null : row.Unit,
            Note = row.Note,
            GroupName = string.IsNullOrWhiteSpace(row.Group) ? null : row.Group
        }).ToList(),
        Steps = form.Steps.Select(step => step ?? "").ToList()
    };

    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    // The other way: a saved recipe becomes form text. Amounts are written the Danish way ("1,5").
    public static AdminRecipeForm ToForm(AdminRecipeSaveRequest r) => new()
    {
        Title = r.Title,
        ShortDescription = r.ShortDescription,
        Introduction = r.Introduction,
        CategorySlug = r.CategorySlug,
        PrepMinutes = r.PrepMinutes.ToString(CultureInfo.InvariantCulture),
        CookMinutes = r.CookMinutes.ToString(CultureInfo.InvariantCulture),
        Servings = r.Servings.ToString(CultureInfo.InvariantCulture),
        Calories = Text(r.Calories),
        ProteinG = Text(r.ProteinG),
        CarbsG = Text(r.CarbsG),
        FatG = Text(r.FatG),
        FiberG = Text(r.FiberG),
        SugarG = Text(r.SugarG),
        SaltG = Text(r.SaltG),
        SaturatedFatG = Text(r.SaturatedFatG),
        IsPublished = r.IsPublished,
        IsFavorite = r.IsFavorite,
        ImageAlt = r.ImageAlt,
        Ingredients = r.Ingredients.Select(i => new AdminIngredientRow
        {
            Name = i.Name,
            Amount = Text(i.Amount),
            Unit = i.Unit,
            Note = i.Note,
            Group = i.GroupName
        }).ToList(),
        Steps = r.Steps.ToList()
    };
    
    // The chosen picture, if any, with the quick checks that save a round trip. The API checks everything again.
    public static IFormFile? ReadImage(HttpContext? http, AdminRecipeForm form, Dictionary<string, string[]> errors)
    {
        var file = http?.Request.HasFormContentType == true ? http.Request.Form.Files.GetFile("ImageFile") : null;
        if (file is null || file.Length == 0) return null;

        if (file.Length > RecipeImageSpec.MaxUploadBytes) errors["Image"] = ["too_large"];
        else if (string.IsNullOrWhiteSpace(form.ImageAlt)) errors["ImageAlt"] = ["required"];

        return file;
    }

    // The error code to show when a picture upload did not succeed, or null when it did.
    public static string? ImageProblem(ApiResponse<AdminRecipeImageResponse> result) => result.Status switch
    {
        ApiStatus.Ok => null,
        ApiStatus.Invalid => result.Errors is not null && result.Errors.TryGetValue("Image", out var codes) && codes.Length > 0
            ? codes[0]
            : "invalid_image",
        _ => "unavailable"
    };

    private static string? Text(decimal? value) => value?.ToString("0.##", Danish);
    private static int ParseWhole(string? text, string key, Dictionary<string, string[]> errors, bool required)
    {
        var value = text?.Trim();

        if (string.IsNullOrEmpty(value))
        {
            if (required) errors[key] = ["required"];
            return 0;
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            errors[key] = ["number"];
            return 0;
        }

        return number;
    }

    // Accepts "1,5" and "1.5". Signs and thousands separators are not accepted.
    private static decimal? ParseDecimal(string? text, string key, Dictionary<string, string[]> errors)
    {
        var value = text?.Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(value)) return null;

        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
        {
            errors[key] = ["number"];
            return null;
        }

        return number;
    }
}