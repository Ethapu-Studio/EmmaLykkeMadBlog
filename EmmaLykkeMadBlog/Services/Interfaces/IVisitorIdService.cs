namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IVisitorIdService
{
    void Prepare(HttpContext http);

    string? GetDailyId(HttpContext http);
}
