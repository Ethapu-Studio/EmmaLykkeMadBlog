namespace EmmaLykkeMadBlog.DTOs;

// The shape of the API's 400 answer. Only the error codes are used, never any wording.
public class ApiValidationProblem
{
    public Dictionary<string, string[]>? Errors { get; set; }
}