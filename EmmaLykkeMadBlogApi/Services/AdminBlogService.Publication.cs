using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EmmaLykkeMadBlog.Services;

public sealed partial class AdminBlogService
{
    // ---------- Publication ----------

    public Task<AdminBlogDraftResult> PublishAsync(
        Guid adminId,
        int articleId,
        string? version,
        CancellationToken ct) =>
        ExecuteLifecycleAsync(
            adminId,
            articleId,
            version,
            "publish_article",
            async token =>
            {
                var article =
                    await repository.GetArticleForUpdateAsync(
                        articleId, token);

                if (article is null)
                    return AdminBlogDraftResult.Fail("not_found");

                var draft =
                    await repository.GetRevisionForUpdateAsync(
                        articleId,
                        BlogRevisionState.Draft,
                        token);

                if (draft is null)
                    return AdminBlogDraftResult.Fail("no_draft");

                if (!BlogRevisionVersion.Matches(draft, version))
                {
                    return AdminBlogDraftResult.Fail(
                        "draft_changed");
                }

                var request = MapDraft(draft);

                var errors = BlogContentValidator.Validate(
                    request,
                    publishing: true);

                if (errors.Count != 0)
                    return AdminBlogDraftResult.Invalid(errors);

                var referenceErrors =
                    await ValidateDraftReferencesAsync(
                        articleId,
                        request,
                        publishing: true,
                        ct: token);

                if (referenceErrors.Count != 0)
                {
                    return AdminBlogDraftResult.Invalid(
                        referenceErrors);
                }

                // Load the previous published images so
                // identical generated crops can be reused.
                var published =
                    await repository.GetRevisionForUpdateAsync(
                        articleId,
                        BlogRevisionState.Published,
                        token);

                await PreparePublicationImagesAsync(
                    draft,
                    published,
                    token);

                var previousUpdate = published is null ||
                    draft.UpdatedAt >= published.UpdatedAt
                        ? draft.UpdatedAt
                        : published.UpdatedAt;

                var now = BlogRevisionVersion.Next(
                    previousUpdate);

                // Remove the previous published revision first
                // to avoid a temporary unique-index conflict.
                // Both saves occur in the same transaction.
                if (published is not null)
                {
                    repository.RemoveRevision(published);

                    await repository.SaveChangesAsync(token);
                }

                draft.State = BlogRevisionState.Published;
                draft.UpdatedAt = now;

                draft.ReadingMinutes =
                    BlogContentValidator
                        .CalculateReadingMinutes(request);

                article.PublishedAt ??= now;

                await repository.SaveChangesAsync(token);

                return LifecycleSuccess(article, draft);
            },
            ct);

    // ---------- Unpublication ----------

    public Task<AdminBlogDraftResult> UnpublishAsync(
        Guid adminId,
        int articleId,
        string? version,
        CancellationToken ct) =>
        ExecuteLifecycleAsync(
            adminId,
            articleId,
            version,
            "unpublish_article",
            async token =>
            {
                var article =
                    await repository.GetArticleForUpdateAsync(
                        articleId, token);

                if (article is null)
                    return AdminBlogDraftResult.Fail("not_found");

                var draft =
                    await repository
                        .GetRevisionMetadataForUpdateAsync(
                            articleId,
                            BlogRevisionState.Draft,
                            token);

                var published =
                    await repository.GetRevisionForUpdateAsync(
                        articleId,
                        BlogRevisionState.Published,
                        token);

                if (published is null)
                {
                    return AdminBlogDraftResult.Fail(
                        "not_published");
                }

                var baseline = draft ?? published;

                if (!BlogRevisionVersion.Matches(
                    baseline, version))
                {
                    return AdminBlogDraftResult.Fail(
                        "draft_changed");
                }

                // Public delivery is revoked by the
                // revision and article state changes.

                var previousUpdate =
                    baseline.UpdatedAt >= published.UpdatedAt
                        ? baseline.UpdatedAt
                        : published.UpdatedAt;

                var now = BlogRevisionVersion.Next(
                    previousUpdate);

                if (draft is null)
                {
                    // Preserve the published content as a draft.
                    // Retain original source IDs and crop settings,
                    // but remove generated image references.
                    foreach (var image in published.Images)
                    {
                        image.ImagePath = null;
                    }

                    published.State = BlogRevisionState.Draft;
                    draft = published;
                }
                else
                {
                    // Preserve the administrator's newer work.
                    repository.RemoveRevision(published);
                }

                draft.UpdatedAt = now;

                article.PublishedAt = null;
                article.IsFeatured = false;

                await repository.SaveChangesAsync(token);

                return LifecycleSuccess(article, draft);
            },
            ct);

    // ---------- Discard unpublished changes ----------

    public Task<AdminBlogDraftResult> DiscardDraftAsync(
        Guid adminId,
        int articleId,
        string? version,
        CancellationToken ct) =>
        ExecuteLifecycleAsync(
            adminId,
            articleId,
            version,
            "discard_draft",
            async token =>
            {
                var article =
                    await repository.GetArticleForUpdateAsync(
                        articleId, token);

                if (article is null)
                    return AdminBlogDraftResult.Fail("not_found");

                var draft =
                    await repository
                        .GetRevisionMetadataForUpdateAsync(
                            articleId,
                            BlogRevisionState.Draft,
                            token);

                if (draft is null)
                    return AdminBlogDraftResult.Fail("no_draft");

                if (!BlogRevisionVersion.Matches(draft, version))
                {
                    return AdminBlogDraftResult.Fail(
                        "draft_changed");
                }

                var published =
                    await repository
                        .GetRevisionMetadataForUpdateAsync(
                            articleId,
                            BlogRevisionState.Published,
                            token);

                if (published is null)
                {
                    // A never-published draft has no public
                    // version to preserve.
                    repository.RemoveArticle(article);

                    await repository.SaveChangesAsync(token);

                    return new AdminBlogDraftResult("ok");
                }

                // Delete only the draft revision.
                // The published article remains unchanged.
                repository.RemoveRevision(draft);

                await repository.SaveChangesAsync(token);

                return LifecycleSuccess(article, published);
            },
            ct);

    // ---------- Permanently delete an article ----------

    public Task<AdminBlogDraftResult> DeleteArticleAsync(
        Guid adminId,
        int articleId,
        string? version,
        CancellationToken ct) =>
        ExecuteLifecycleAsync(
            adminId,
            articleId,
            version,
            "delete_article",
            async token =>
            {
                var article =
                    await repository.GetArticleForUpdateAsync(
                        articleId, token);

                if (article is null)
                    return AdminBlogDraftResult.Fail("not_found");

                var draft =
                    await repository
                        .GetRevisionMetadataForUpdateAsync(
                            articleId,
                            BlogRevisionState.Draft,
                            token);

                var published =
                    await repository.GetRevisionForUpdateAsync(
                        articleId,
                        BlogRevisionState.Published,
                        token);

                var baseline = draft ?? published;

                if (baseline is null ||
                    !BlogRevisionVersion.Matches(
                        baseline, version))
                {
                    return AdminBlogDraftResult.Fail(
                        "draft_changed");
                }

                // Removing the article revokes public image
                // access when the transaction commits.
                // Physical file cleanup occurs separately.

                // Database cascades remove revisions, blocks
                // and image placements. Shared original
                // photographs are deliberately retained.
                repository.RemoveArticle(article);

                await repository.SaveChangesAsync(token);

                return new AdminBlogDraftResult("ok");
            },
            ct);

    // ---------- Lifecycle transaction handling ----------

    private async Task<AdminBlogDraftResult>
        ExecuteLifecycleAsync(
            Guid adminId,
            int articleId,
            string? version,
            string operation,
            Func<CancellationToken,
                Task<AdminBlogDraftResult>> action,
            CancellationToken ct)
    {
        if (adminId == Guid.Empty)
            return AdminBlogDraftResult.Fail("denied");

        if (articleId <= 0)
            return AdminBlogDraftResult.Fail("not_found");

        if (string.IsNullOrWhiteSpace(version) ||
            version.Length > 128)
        {
            return AdminBlogDraftResult.Fail("draft_changed");
        }

        AdminBlogDraftResult result;

        try
        {
            result = await repository.ExecuteAsync(action, ct);
        }
        catch (BlogPublicationMediaException ex)
        {
            logger.LogWarning(
                "Blog media preparation failed during {Operation}: {Code}",
                operation,
                ex.Code);

            return AdminBlogDraftResult.Fail(ex.Code);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AdminBlogDraftResult.Fail("draft_changed");
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException pg &&
                  IsConflict(pg))
        {
            logger.LogWarning(
                "Blog lifecycle conflict during {Operation}: {SqlState}",
                operation,
                pg.SqlState);

            return AdminBlogDraftResult.Fail("conflict");
        }
        catch (PostgresException ex) when (IsConflict(ex))
        {
            logger.LogWarning(
                "Blog lifecycle conflict during {Operation}: {SqlState}",
                operation,
                ex.SqlState);

            return AdminBlogDraftResult.Fail("conflict");
        }

        if (result.Succeeded)
        {
            logger.LogInformation(
                "Admin {UserId} performed {Operation} on article {ArticleId}",
                adminId,
                operation,
                articleId);
        }

        return result;
    }

    private static AdminBlogDraftResult LifecycleSuccess(
        BlogArticle article,
        BlogArticleRevision revision) =>
        AdminBlogDraftResult.Ok(
            new AdminBlogSaveResponse(
                article.Id,
                article.Slug,
                BlogRevisionVersion.Create(revision),
                revision.UpdatedAt));

    private async Task PreparePublicationImagesAsync(
        BlogArticleRevision target,
        BlogArticleRevision? previousPublished,
        CancellationToken ct)
    {
        if (target.Images.Count == 0)
            return;

        // A repository execution strategy may retry a
        // transaction. Never immediately delete generated
        // files if a database commit outcome is uncertain.
        //
        // Unreferenced generated files remain private
        // and are handled by delayed reconciliation.
        var createdPaths = new List<string>();

        try
        {
            await publicationMedia.PrepareAsync(
                target,
                previousPublished,
                createdPaths,
                ct);

            // Publication must fail if any image
            // placement lacks a generated photograph.
            if (target.Images.Any(image =>
                string.IsNullOrWhiteSpace(image.ImagePath)))
            {
                throw new BlogPublicationMediaException(
                    "media_unavailable");
            }
        }
        finally
        {
            if (createdPaths.Count > 0)
            {
                logger.LogDebug(
                    "Prepared {Count} generated blog photographs for article {ArticleId}",
                    createdPaths.Count,
                    target.ArticleId);
            }
        }
    }

    public async Task<AdminBlogDraftResult>
        DeleteUnpublishedDraftAsync(
            Guid adminId,
            int articleId,
            DateTime expectedUpdatedAt,
            CancellationToken ct)
    {
        if (adminId == Guid.Empty)
            return AdminBlogDraftResult.Fail("denied");

        if (articleId <= 0 ||
            expectedUpdatedAt.Kind != DateTimeKind.Utc ||
            expectedUpdatedAt == default)
        {
            return AdminBlogDraftResult.Fail("invalid");
        }

        try
        {
            var result = await repository.ExecuteAsync(
                async token =>
                {
                    var article =
                        await repository.GetArticleForUpdateAsync(
                            articleId, token);

                    if (article is null)
                    {
                        return AdminBlogDraftResult.Fail(
                            "not_found");
                    }

                    if (article.PublishedAt is not null)
                    {
                        return AdminBlogDraftResult.Fail(
                            "already_published");
                    }

                    // Never delete an article retaining
                    // a published revision.
                    var published =
                        await repository
                            .GetRevisionMetadataForUpdateAsync(
                                articleId,
                                BlogRevisionState.Published,
                                token);

                    if (published is not null)
                    {
                        return AdminBlogDraftResult.Fail(
                            "already_published");
                    }

                    var draft =
                        await repository
                            .GetRevisionMetadataForUpdateAsync(
                                articleId,
                                BlogRevisionState.Draft,
                                token);

                    if (draft is null)
                    {
                        return AdminBlogDraftResult.Fail(
                            "no_draft");
                    }

                    if (draft.UpdatedAt != expectedUpdatedAt)
                    {
                        return AdminBlogDraftResult.Fail(
                            "draft_changed");
                    }

                    // Delete only the article and its owned
                    // revisions, blocks and image records.
                    repository.RemoveArticle(article);

                    await repository.SaveChangesAsync(token);

                    // Successful deletion has no article
                    // payload because the article is gone.
                    return new AdminBlogDraftResult("ok");
                },
                ct);

            if (result.Succeeded)
            {
                logger.LogInformation(
                    "Admin {UserId} deleted unpublished blog draft {ArticleId}",
                    adminId,
                    articleId);
            }

            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            return AdminBlogDraftResult.Fail(
                "draft_changed");
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is Npgsql.PostgresException postgres &&
            IsConflict(postgres))
        {
            return AdminBlogDraftResult.Fail(
                "conflict");
        }
        catch (Npgsql.PostgresException ex) when (
            IsConflict(ex))
        {
            return AdminBlogDraftResult.Fail(
                "conflict");
        }
    }
}
