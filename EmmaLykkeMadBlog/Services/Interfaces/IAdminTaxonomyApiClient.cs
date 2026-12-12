using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public sealed record TaxonomyApiResult(
    int Status,
    string Code,
    AdminTaxonomyResponse? Value = null);

public interface IAdminTaxonomyApiClient
{
    Task<TaxonomyApiResult> GetAsync(
        string token, CancellationToken ct);

    Task<TaxonomyApiResult> CreateCategoryAsync(
        string token, string name, CancellationToken ct);

    Task<TaxonomyApiResult> RenameCategoryAsync(
        string token, int id, string name, CancellationToken ct);

    Task<TaxonomyApiResult> DeleteCategoryAsync(
        string token, int id, CancellationToken ct);

    Task<TaxonomyApiResult> ReorderCategoriesAsync(
        string token,
        AdminCategoryOrderRequest request,
        CancellationToken ct);

    Task<TaxonomyApiResult> CreateTagAsync(
        string token, string name, CancellationToken ct);

    Task<TaxonomyApiResult> RenameTagAsync(
        string token, int id, string name, CancellationToken ct);

    Task<TaxonomyApiResult> DeleteTagAsync(
        string token, int id, bool confirmed, CancellationToken ct);
}
