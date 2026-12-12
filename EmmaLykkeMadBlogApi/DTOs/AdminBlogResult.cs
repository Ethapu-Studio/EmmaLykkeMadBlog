using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.DTOs;

public sealed record AdminBlogResult(
    string Code,
    AdminBlogSaveResponse? Article = null)
{
    public bool Succeeded => Code == "ok";

    public static AdminBlogResult Ok(
        AdminBlogSaveResponse? article = null) =>
        new("ok", article);

    public static AdminBlogResult Fail(string code) =>
        new(code);
}
