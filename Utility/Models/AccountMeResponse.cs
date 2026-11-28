namespace EmmaLykkeMadBlog.Utility.Models;

public record AccountMeResponse(
    Guid Id, 
    string DisplayName, 
    bool IsAdmin);
