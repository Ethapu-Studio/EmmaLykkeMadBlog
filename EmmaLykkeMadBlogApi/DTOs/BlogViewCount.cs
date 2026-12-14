namespace EmmaLykkeMadBlog.DTOs;

// Counts waiting to be saved for one blog article on one day.
public record BlogViewCount(int ArticleId, DateOnly Day, int Views, int NewVisitors);
