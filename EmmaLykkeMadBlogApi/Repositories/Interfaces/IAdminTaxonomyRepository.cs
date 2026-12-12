using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface IAdminTaxonomyRepository
{
    Task<AdminTaxonomyResponse> GetAsync(CancellationToken ct);

    Task<List<Category>> GetCategoriesAsync(CancellationToken ct);
    Task<List<Tag>> GetTagsAsync(CancellationToken ct);

    Task<List<string>> GetCategoryRecipeSlugsAsync(
        int categoryId, CancellationToken ct);

    Task<List<string>> GetTagRecipeSlugsAsync(
        int tagId, CancellationToken ct);

    void AddCategory(Category category);
    void AddTag(Tag tag);

    void RemoveCategory(Category category);
    void RemoveTag(Tag tag);

    Task RemoveTagAssociationsAsync(
        int tagId, CancellationToken ct);

    Task SaveChangesAsync(CancellationToken ct);

    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken ct);
}
