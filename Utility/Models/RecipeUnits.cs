namespace EmmaLykkeMadBlog.Utility.Models;

// The one list of units. The form's dropdown and the API's validation both use it.
// No unit at all (for example "salt") is expressed as an empty unit.
public static class RecipeUnits
{
    public static readonly IReadOnlyList<string> All =
    [
        "g", "kg", "ml", "dl", "l", "tsk.", "spsk.", "stk.", "fed", "bundt", "knivspids", "dåse"
    ];
}