using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminTaxonomyService
{
    Task<AdminTaxonomyResponse> GetAsync(CancellationToken ct);

    Task<AdminTaxonomyResult> CreateCategoryAsync(
        Guid adminId, string? name, CancellationToken ct);

    Task<AdminTaxonomyResult> RenameCategoryAsync(
        Guid adminId, int id, string? name, CancellationToken ct);

    Task<AdminTaxonomyResult> DeleteCategoryAsync(
        Guid adminId, int id, CancellationToken ct);

    Task<AdminTaxonomyResult> ReorderCategoriesAsync(
        Guid adminId,
        AdminCategoryOrderRequest request,
        CancellationToken ct);

    Task<AdminTaxonomyResult> CreateTagAsync(
        Guid adminId, string? name, CancellationToken ct);

    Task<AdminTaxonomyResult> RenameTagAsync(
        Guid adminId, int id, string? name, CancellationToken ct);

    Task<AdminTaxonomyResult> DeleteTagAsync(
        Guid adminId, int id, bool confirmed, CancellationToken ct);
}
