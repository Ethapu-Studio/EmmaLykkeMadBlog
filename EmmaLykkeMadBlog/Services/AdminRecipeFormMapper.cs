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

    private static List<AdminRecipeReferenceRequest>?
        ParseReferences(
            AdminRecipeForm form,
            Dictionary<string, string[]> errors)
    {
        if (!form.ReferencesPresent)
            return null;

        var rows = form.References ??
            new List<AdminRecipeReferenceRow>();

        var result =
            new List<AdminRecipeReferenceRequest>();

        // The editor never needs more than five physical rows.
        // Reject oversized or manipulated submissions.
        if (rows.Count > RecipeReferenceRules.MaxReferences)
        {
            errors["References"] = ["too_many"];
            return null;
        }

        var recipeIds = new HashSet<int>();
        var articleIds = new HashSet<int>();

        var externalUrls = new HashSet<string>(
            StringComparer.Ordinal);

        // A trailing empty row is not a saved reference.
        // Keep the remaining rows in their submitted order.
        var activeRows = rows
            .Where(row => row is null || !row.IsEmpty())
            .ToList();

        // The editor uses contiguous indexes for active rows.
        // Reject gaps instead of silently shifting error keys.
        for (var index = 0;
             index < activeRows.Count;
             index++)
        {
            if (!ReferenceEquals(
                    activeRows[index],
                    rows[index]))
            {
                errors["References"] = ["invalid_order"];
                return null;
            }
        }

        for (var index = 0;
             index < activeRows.Count;
             index++)
        {
            var row = activeRows[index];
            var key = $"References[{index}]";

            if (row is null)
            {
                errors[key] = ["invalid"];
                continue;
            }

            // Article IDs belong only to article references.
            // Reject manipulated rows rather than ignoring
            // an unexpected article identity.
            if (row.Kind != RecipeReferenceKinds.Article &&
                !string.IsNullOrWhiteSpace(row.ArticleId))
            {
                errors[key] = ["mixed_type"];
                continue;
            }

            // ---------- Internal blog article ----------

            if (row.Kind == RecipeReferenceKinds.Article)
            {
                if (!int.TryParse(
                        row.ArticleId,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out var articleId) ||
                    articleId <= 0)
                {
                    errors[key] = ["invalid_article"];
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(row.RecipeId) ||
                    !string.IsNullOrWhiteSpace(row.Url) ||
                    !string.IsNullOrWhiteSpace(row.Title) ||
                    !string.IsNullOrWhiteSpace(
                        row.DurationMinutes))
                {
                    errors[key] = ["mixed_type"];
                    continue;
                }

                if (!articleIds.Add(articleId))
                {
                    errors[key] = ["duplicate_article"];
                    continue;
                }

                result.Add(new AdminRecipeReferenceRequest
                {
                    ArticleId = articleId
                });

                continue;
            }

            // ---------- Internal recipe ----------

            if (row.Kind == RecipeReferenceKinds.Recipe)
            {
                if (!int.TryParse(
                        row.RecipeId,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out var recipeId) ||
                    recipeId <= 0)
                {
                    errors[key] = ["invalid_recipe"];
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(row.Url) ||
                    !string.IsNullOrWhiteSpace(row.Title) ||
                    !string.IsNullOrWhiteSpace(
                        row.DurationMinutes))
                {
                    errors[key] = ["mixed_type"];
                    continue;
                }

                if (!recipeIds.Add(recipeId))
                {
                    errors[key] = ["duplicate_recipe"];
                    continue;
                }

                result.Add(new AdminRecipeReferenceRequest
                {
                    RecipeId = recipeId
                });

                continue;
            }

            // ---------- External resource ----------

            if (row.Kind != RecipeReferenceKinds.External)
            {
                errors[key] = ["invalid_type"];
                continue;
            }

            var valid = true;

            if (!string.IsNullOrWhiteSpace(row.RecipeId))
            {
                errors[key] = ["mixed_type"];
                valid = false;
            }

            var title = row.Title?.Trim();

            if (string.IsNullOrWhiteSpace(title))
            {
                errors[$"{key}.Title"] = ["required"];
                valid = false;
            }
            else if (title.Length >
                RecipeReferenceRules.MaxTitleLength)
            {
                errors[$"{key}.Title"] = ["too_long"];
                valid = false;
            }
            else if (title.Any(char.IsControl))
            {
                errors[$"{key}.Title"] = ["invalid"];
                valid = false;
            }

            var url = row.Url?.Trim();

            if (string.IsNullOrWhiteSpace(url))
            {
                errors[$"{key}.Url"] = ["required"];
                valid = false;
            }
            else if (!TryNormalizeReferenceUrl(
                url, out var normalizedUrl))
            {
                errors[$"{key}.Url"] = ["invalid_url"];
                valid = false;
            }
            else
            {
                url = normalizedUrl;

                if (!externalUrls.Add(url))
                {
                    errors[$"{key}.Url"] = ["duplicate_url"];
                    valid = false;
                }
            }

            var duration = 0;

            if (string.IsNullOrWhiteSpace(
                row.DurationMinutes))
            {
                errors[$"{key}.DurationMinutes"] =
                    ["required"];

                valid = false;
            }
            else if (!int.TryParse(
                    row.DurationMinutes.Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out duration))
            {
                errors[$"{key}.DurationMinutes"] =
                    ["invalid"];

                valid = false;
            }
            else if (
                duration < RecipeReferenceRules.MinDurationMinutes ||
                duration > RecipeReferenceRules.MaxDurationMinutes)
            {
                errors[$"{key}.DurationMinutes"] =
                    ["out_of_range"];

                valid = false;
            }

            if (!valid)
                continue;

            result.Add(new AdminRecipeReferenceRequest
            {
                Title = title,
                Url = url,
                DurationMinutes = duration
            });
        }

        return result;
    }

    private static bool TryNormalizeReferenceUrl(
        string? value,
        out string normalized)
    {
        normalized = "";

        if (string.IsNullOrWhiteSpace(value))
            return false;

        var text = value.Trim();

        if (text.Length > RecipeReferenceRules.MaxUrlLength ||
            text.Any(c => char.IsControl(c) ||
                          char.IsWhiteSpace(c)) ||
            text.Contains('\\'))
        {
            return false;
        }

        if (!Uri.TryCreate(
                text,
                UriKind.Absolute,
                out var uri) ||
            !uri.IsWellFormedOriginalString() ||
            !string.Equals(
                uri.Scheme,
                Uri.UriSchemeHttps,
                StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        if (uri.HostNameType != UriHostNameType.Dns ||
            !uri.Host.Contains('.') ||
            uri.IsLoopback)
        {
            return false;
        }

        normalized = uri.AbsoluteUri;

        return normalized.Length <=
            RecipeReferenceRules.MaxUrlLength;
    }

    public static AdminRecipeSaveRequest ToRequest(AdminRecipeForm form, Dictionary<string, string[]> errors) => new()
    {
        Title = form.Title ?? "",
        ShortDescription = form.ShortDescription ?? "",
        Introduction = form.Introduction,
        CategorySlug = form.CategorySlug ?? "",
        TagIds = ParseTagIds(form, errors),
        References = ParseReferences(form, errors),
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
        Steps = form.Steps.Select(step => step ?? "").ToList(),
        Tips = (form.Tips ?? new List<string>()).Select(tip => tip ?? "").ToList()
    };

    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    // The other way: a saved recipe becomes form text. Amounts are written the Danish way ("1,5").
    public static AdminRecipeForm ToForm(AdminRecipeSaveRequest r) => new()
    {
        Title = r.Title,
        ShortDescription = r.ShortDescription,
        Introduction = r.Introduction,
        CategorySlug = r.CategorySlug,
        ReferencesPresent = true,

        References = (r.References ??
            new List<AdminRecipeReferenceRequest>())
            .Select(reference =>
                reference.RecipeId.HasValue
                    ? new AdminRecipeReferenceRow
                    {
                        Kind = RecipeReferenceKinds.Recipe,
                        RecipeId = reference.RecipeId.Value
                            .ToString(CultureInfo.InvariantCulture)
                    }
                    : reference.ArticleId.HasValue
                        ? new AdminRecipeReferenceRow
                        {
                            Kind = RecipeReferenceKinds.Article,
                            ArticleId = reference.ArticleId.Value
                                .ToString(CultureInfo.InvariantCulture)
                        }
                    : new AdminRecipeReferenceRow
                    {
                        Kind = RecipeReferenceKinds.External,
                        Url = reference.Url,
                        Title = reference.Title,
                        DurationMinutes = reference.DurationMinutes?
                            .ToString(CultureInfo.InvariantCulture)
                    })
            .ToList(),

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
        Steps = r.Steps.ToList(),
        Tips = (r.Tips ?? new List<string>()).ToList()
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