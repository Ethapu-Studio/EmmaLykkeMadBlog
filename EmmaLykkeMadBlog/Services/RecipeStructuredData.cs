using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

/// <summary>
/// Image used for social sharing, derived only from public recipe data.
/// </summary>
public sealed record RecipeSocialImage(
    string Url,
    string Alt,
    int Width,
    int Height);

/// <summary>
/// Creates schema.org Recipe JSON-LD exclusively from the public recipe data
/// that the recipe page itself shows. Values that do not exist are left out.
/// Serialized output is safe for an HTML script element.
/// </summary>
public static class RecipeStructuredData
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.Default,
        WriteIndented = false
    };

    private static readonly CultureInfo Danish =
        CultureInfo.GetCultureInfo("da-DK");

    public static RecipeSocialImage? PrimaryImage(
        RecipeDetailResponse recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        var image = OrEmpty(recipe.Images)
            .Where(i => !string.IsNullOrWhiteSpace(i.ImagePath))
            .OrderBy(i => i.SortOrder)
            .FirstOrDefault();

        var url = ImageUrl(image?.ImagePath ?? recipe.ImagePath);

        if (url is null)
            return null;

        var alt = image?.ImageAlt;

        if (string.IsNullOrWhiteSpace(alt))
            alt = recipe.ImageAlt;

        if (string.IsNullOrWhiteSpace(alt))
            alt = recipe.Title;

        return new RecipeSocialImage(
            url,
            alt.Trim(),
            RecipeImageSpec.MainWidth,
            RecipeImageSpec.MainHeight);
    }

    private const int MetaDescriptionMaxLength = 155;

    /// <summary>
    /// Meta description for the recipe page: the start of the recipe's own
    /// introduction (or the short description when there is none), cut at a
    /// word boundary so search results are not truncated mid-word.
    /// </summary>
    public static string MetaDescription(RecipeDetailResponse recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        var source = !string.IsNullOrWhiteSpace(recipe.Introduction)
            ? recipe.Introduction
            : recipe.ShortDescription;

        var text = string.Join(
            " ",
            (source ?? "").Split(
                (char[]?)null,
                StringSplitOptions.RemoveEmptyEntries));

        if (text.Length <= MetaDescriptionMaxLength)
            return text;

        // Leave room for the ellipsis.
        var cut = text.LastIndexOf(' ', MetaDescriptionMaxLength - 2);

        if (cut < MetaDescriptionMaxLength / 2)
            cut = MetaDescriptionMaxLength - 1;

        return text[..cut].TrimEnd(' ', ',', '.', ';', ':', '-') + "\u2026";
    }

    public static string? Create(RecipeDetailResponse recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        var canonical = PublicWebsiteUrls.Recipe(recipe.Slug);

        if (canonical is null || string.IsNullOrWhiteSpace(recipe.Title))
            return null;

        var data = new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Recipe",
            ["@id"] = canonical + "#recipe",
            ["url"] = canonical,
            ["name"] = recipe.Title.Trim(),
            ["inLanguage"] = "da-DK",

            ["mainEntityOfPage"] =
                new Dictionary<string, object>
                {
                    ["@type"] = "WebPage",
                    ["@id"] = canonical
                },

            ["author"] =
                new Dictionary<string, object>
                {
                    ["@type"] = "Person",
                    ["name"] = "Emma Lykke",
                    ["jobTitle"] = "Autoriseret klinisk diætist",
                    ["url"] = PublicWebsiteUrls.Origin + "/om-kontakt"
                }
        };

        var description = !string.IsNullOrWhiteSpace(recipe.Introduction)
            ? recipe.Introduction
            : recipe.ShortDescription;

        if (!string.IsNullOrWhiteSpace(description))
            data["description"] = description.Trim();

        if (recipe.PublishedAt is { } published && published != default)
            data["datePublished"] = Timestamp(published);

        var images = OrEmpty(recipe.Images)
            .Where(i => !string.IsNullOrWhiteSpace(i.ImagePath))
            .OrderBy(i => i.SortOrder)
            .Select(i => ImageUrl(i.ImagePath))
            .Where(u => u is not null)
            .Select(u => u!)
            .Distinct()
            .Take(RecipeImageSpec.MaxImages)
            .ToList();

        if (images.Count == 0 && ImageUrl(recipe.ImagePath) is { } single)
            images.Add(single);

        if (images.Count > 0)
            data["image"] = images;

        if (Duration(recipe.PrepMinutes) is { } prep)
            data["prepTime"] = prep;

        if (Duration(recipe.CookMinutes) is { } cook)
            data["cookTime"] = cook;

        if (Duration(recipe.TotalMinutes) is { } total)
            data["totalTime"] = total;

        if (recipe.Servings > 0)
        {
            data["recipeYield"] = recipe.Servings == 1
                ? "1 portion"
                : $"{recipe.Servings} portioner";
        }

        if (!string.IsNullOrWhiteSpace(recipe.CategoryName))
            data["recipeCategory"] = recipe.CategoryName.Trim();

        IEnumerable<string> tags = OrEmpty(recipe.TagItems).Count > 0
            ? OrEmpty(recipe.TagItems).Select(t => t.Name)
            : OrEmpty(recipe.Tags);

        var keywords = tags
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (keywords.Count > 0)
            data["keywords"] = string.Join(", ", keywords);

        var ingredients = OrEmpty(recipe.IngredientGroups)
            .SelectMany(g => OrEmpty(g.Ingredients))
            .Select(IngredientLine)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();

        if (ingredients.Count > 0)
            data["recipeIngredient"] = ingredients;

        // The number counts every step, so it matches the "trin-N" anchor on the recipe page.
        var steps = OrEmpty(recipe.Steps)
            .Select((s, index) => (Step: s, Number: index + 1))
            .Where(x => !string.IsNullOrWhiteSpace(x.Step.Instruction))
            .Select(x => (object)new Dictionary<string, object>
            {
                ["@type"] = "HowToStep",
                ["text"] = x.Step.Instruction.Trim(),
                ["url"] = canonical + "#trin-" + x.Number.ToString(CultureInfo.InvariantCulture)
            })
            .ToList();

        if (steps.Count > 0)
            data["recipeInstructions"] = steps;

        var nutrition = Nutrition(recipe.Nutrition);

        if (nutrition is not null)
            data["nutrition"] = nutrition;

        // Do not use UnsafeRelaxedJsonEscaping.
        // The default encoder escapes HTML-sensitive characters,
        // preventing recipe text from closing a script element.
        var json = JsonSerializer.Serialize(data, JsonOptions);

        // Defense in depth: no literal tag characters may appear.
        // If they do, structured data is left out instead of risking the page.
        if (json.Contains('<') || json.Contains('>'))
            return null;

        return json;
    }

    private static string? ImageUrl(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
            return null;

        var url = PublicWebsiteUrls.Origin + MediaUrls.Main(imagePath);

        return Uri.IsWellFormedUriString(url, UriKind.Absolute)
            ? url
            : null;
    }

    // Same wording as the visible ingredient list on the recipe page.
    private static string IngredientLine(RecipeIngredientResponse i)
    {
        var amount = i.Amount is null
            ? (i.Unit ?? "")
            : $"{i.Amount.Value.ToString("0.##", Danish)} {i.Unit}".Trim();

        var name = string.IsNullOrWhiteSpace(i.Note)
            ? i.Name
            : $"{i.Name}, {i.Note}";

        return $"{amount} {name}".Trim();
    }

    private static Dictionary<string, object>? Nutrition(
        RecipeNutritionResponse? n)
    {
        if (n is null)
            return null;

        var result = new Dictionary<string, object>
        {
            ["@type"] = "NutritionInformation"
        };

        if (n.Calories is { } kcal)
            result["calories"] = Number(kcal) + " calories";

        AddGrams(result, "fatContent", n.FatG);
        AddGrams(result, "saturatedFatContent", n.SaturatedFatG);
        AddGrams(result, "carbohydrateContent", n.CarbsG);
        AddGrams(result, "sugarContent", n.SugarG);
        AddGrams(result, "fiberContent", n.FiberG);
        AddGrams(result, "proteinContent", n.ProteinG);

        return result.Count > 1 ? result : null;
    }

    private static void AddGrams(
        Dictionary<string, object> target,
        string key,
        decimal? value)
    {
        if (value is { } v)
            target[key] = Number(v) + " grams";
    }

    private static string Number(decimal value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string? Duration(int minutes)
    {
        if (minutes <= 0)
            return null;

        var hours = minutes / 60;
        var rest = minutes % 60;

        return "PT"
            + (hours > 0 ? hours.ToString(CultureInfo.InvariantCulture) + "H" : "")
            + (rest > 0 ? rest.ToString(CultureInfo.InvariantCulture) + "M" : "");
    }

    private static string Timestamp(DateTime value)
    {
        // Persisted publication timestamps use UTC.
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

        return utc.ToString(
            "yyyy-MM-dd'T'HH:mm:ss'Z'",
            CultureInfo.InvariantCulture);
    }

    private static IReadOnlyList<T> OrEmpty<T>(IReadOnlyList<T>? list) =>
        list ?? [];
}
