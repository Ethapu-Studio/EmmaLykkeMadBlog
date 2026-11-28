using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.DTOs;

// Either the saved recipe, or validation errors as codes keyed by field.
public record AdminRecipeSaveResult(
    AdminRecipeSaveResponse? Recipe,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public bool Succeeded => Recipe is not null;
}