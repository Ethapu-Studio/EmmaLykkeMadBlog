namespace EmmaLykkeMadBlog.Utility.Models;

public class AdminRecipeIngredientRequest
{
    public string Name { get; set; } = "";
    public decimal? Amount { get; set; }
    public string? Unit { get; set; }
    public string? Note { get; set; }
    // Carried through the form unseen, so editing a recipe never loses a heading like "Til dejen".
    public string? GroupName { get; set; }
}