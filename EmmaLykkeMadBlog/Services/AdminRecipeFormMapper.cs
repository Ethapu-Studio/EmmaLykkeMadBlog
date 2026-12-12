using System.Globalization;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Http;

namespace EmmaLykkeMadBlog.Services;

// Turns the form (text) into the API request. Danish numbers like "1,5" are read here, on the server.
// Rows keep their place (empty ones included), so the API's error keys point at the right row.
public static class AdminRecipeFormMapper
{
    private static List<int>? ParseTagIds(
        AdminRecipeForm form,
        Dictionary<string, string[]> errors)
    {
        if (!form.TagsPresent)
            return null;

        var values = form.TagIds ?? new List<string>();

        if (values.Count > 100)
        {
            errors["TagIds"] = ["too_many"];
            return null;
        }

        var ids = new List<int>();
        var seen = new HashSet<int>();

        foreach (var value in values)
        {
            if (!int.TryParse(
                    value,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var id) ||
                id <= 0)
            {
                errors["TagIds"] = ["invalid"];
                return null;
            }

            if (!seen.Add(id))
            {
                errors["TagIds"] = ["duplicate"];
                return null;
            }

            ids.Add(id);
        }

        return ids;
    }

    public static AdminRecipeSaveRequest ToRequest(AdminRecipeForm form, Dictionary<string, string[]> errors) => new()
    {
        Title = form.Title ?? "",
        ShortDescription = form.ShortDescription ?? "",
        Introduction = form.Introduction,
        CategorySlug = form.CategorySlug ?? "",
        TagIds = ParseTagIds(form, errors),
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
        TagsPresent = true,
        TagIds = r.TagIds?
            .Select(id => id.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .ToList() ?? new List<string>(),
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