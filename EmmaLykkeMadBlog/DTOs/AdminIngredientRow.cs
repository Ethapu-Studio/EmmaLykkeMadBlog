using System.Text.Json.Serialization;

namespace EmmaLykkeMadBlog.DTOs;

// One ingredient row in the add/edit form. The amount stays text until the server reads it (Danish comma).
public class AdminIngredientRow
{
    public string? Name { get; set; }
    public string? Amount { get; set; }
    public string? Unit { get; set; }
    public string? Note { get; set; }
    public string? Group { get; set; }

    [JsonIgnore]
    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(Amount) &&
        string.IsNullOrWhiteSpace(Unit) && string.IsNullOrWhiteSpace(Note);
}