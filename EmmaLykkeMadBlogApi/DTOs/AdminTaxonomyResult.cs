namespace EmmaLykkeMadBlog.DTOs;

public sealed record AdminTaxonomyResult(string Code)
{
    public bool Succeeded => Code == "ok";
}
