using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.DTOs;

public sealed record AdminBlogDraftResult(
    string Code,
    AdminBlogSaveResponse? Article = null,
    IReadOnlyDictionary<string, string[]>? Errors = null)
{
    public bool Succeeded => Code == "ok";

    public static AdminBlogDraftResult Ok(
        AdminBlogSaveResponse article) =>
        new("ok", article);

    public static AdminBlogDraftResult Fail(
        string code) =>
        new(code);

    public static AdminBlogDraftResult Invalid(
        IReadOnlyDictionary<string, string[]> errors) =>
        new("invalid", Errors: errors);
}
