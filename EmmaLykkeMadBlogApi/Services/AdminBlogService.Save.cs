using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EmmaLykkeMadBlog.Services;

public sealed partial class AdminBlogService
{
    // One transaction for content and publication state.
    //
    // Do not call SaveDraftAsync, PublishAsync or
    // UnpublishAsync from this operation: those methods
    // establish their own repository transactions.
    public async Task<AdminBlogDraftResult> SaveArticleAsync(
        Guid adminId,
        AdminBlogAtomicSaveRequest request,
        CancellationToken ct)
    {
        if (adminId == Guid.Empty)
        {
            return AdminBlogDraftResult.Fail("denied");
        }

        if (request is null ||
            request.Draft is null ||
            request.ArticleId is <= 0)
        {
            return AdminBlogDraftResult.Fail("invalid");
        }

        var content = request.Draft;
        var publishing = request.IsPublished;
        var creating = request.ArticleId is null;

        var errors = BlogContentValidator.Validate(
            content,
            publishing);

        if (errors.Count != 0)
        {
            return AdminBlogDraftResult.Invalid(errors);
        }

        // New articles have no previous revision.
        // Existing articles must supply their exact
        // server-generated revision version.
        if (creating)
        {
            if (!string.IsNullOrEmpty(content.Version))
            {
                return AdminBlogDraftResult.Fail(
                    "draft_changed");
            }
        }
        else if (string.IsNullOrWhiteSpace(content.Version) ||
                 content.Version.Length > 128 ||
                 content.Version.Any(char.IsControl))
        {
            return AdminBlogDraftResult.Fail(
                "draft_changed");
        }

        // Generated photographs remain private until
        // the publication transaction commits.

        AdminBlogDraftResult result;

        try
        {
            result = await repository.ExecuteAsync(
                async token =>
                {
                    if (creating)
                    {
                        return await CreateAndSaveAsync(
                            content,
                            publishing,
                            token);
                    }

                    return await UpdateAndSaveAsync(
                        request.ArticleId!.Value,
                        content,
                        publishing,
                        token);
                },
                ct);
        }
        catch (BlogPublicationMediaException ex)
        {
            logger.LogWarning(
                "Blog publication media preparation failed: {Code}",
                ex.Code);

            return AdminBlogDraftResult.Fail(ex.Code);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AdminBlogDraftResult.Fail(
                "draft_changed");
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException pg &&
                  IsConflict(pg))
        {
            logger.LogWarning(
                "Atomic blog save conflict: {SqlState}",
                pg.SqlState);

            return AdminBlogDraftResult.Fail(
                "conflict");
        }
        catch (PostgresException ex)
            when (IsConflict(ex))
        {
            logger.LogWarning(
                "Atomic blog save conflict: {SqlState}",
                ex.SqlState);

            return AdminBlogDraftResult.Fail(
                "conflict");
        }

        if (result.Succeeded && result.Article is { } article)
        {
            logger.LogInformation(
                "Admin {UserId} saved article {ArticleId}; published: {Published}",
                adminId,
                article.Id,
                publishing);
        }

        return result;
    }

    // ---------- Create and save ----------

    private async Task<AdminBlogDraftResult>
        CreateAndSaveAsync(
            AdminBlogDraftRequest content,
            bool publishing,
            CancellationToken ct)
    {
        // Validate references before adding any entities.
        // ID zero cannot match an existing article.
        var referenceErrors =
            await ValidateDraftReferencesAsync(
                0,
                content,
                publishing,
                ct);

        if (referenceErrors.Count != 0)
        {
            return AdminBlogDraftResult.Invalid(
                referenceErrors);
        }

        var title = content.Title?.Trim() ?? "";

        var baseSlug = MakeSlug(
            title,
            "nyt-blogindlaeg",
            BlogRules.MaxTitleLength);

        var slug = baseSlug;

        // Preserve the existing slug collision strategy.
        for (var i = 2; ; i++)
        {
            if (!await repository.SlugExistsAsync(
                slug, ct))
            {
                break;
            }

            if (i > 100)
            {
                slug = WithUniqueSuffix(
                    baseSlug,
                    BlogRules.MaxTitleLength);

                if (await repository.SlugExistsAsync(
                    slug, ct))
                {
                    return AdminBlogDraftResult.Fail(
                        "conflict");
                }

                break;
            }

            slug = WithSuffix(
                baseSlug,
                i,
                BlogRules.MaxTitleLength);
        }

        var now = BlogRevisionVersion.Next();

        var article = new BlogArticle
        {
            Slug = slug,
            CreatedAt = now,
            PublishedAt = publishing ? now : null,
            IsFeatured = false
        };

        var revision = new BlogArticleRevision
        {
            Article = article,
            State = publishing
                ? BlogRevisionState.Published
                : BlogRevisionState.Draft,
            CreatedAt = now
        };

        ApplyRevisionMetadata(
            revision,
            content,
            now);

        article.Revisions.Add(revision);

        repository.AddArticle(article);

        // Allocate article and revision IDs first.
        // Both database saves are inside the same
        // serializable repository transaction.
        await repository.SaveChangesAsync(ct);

        AddDraftContent(revision, content);

        if (publishing)
        {
            await PreparePublicationImagesAsync(
                revision,
                previousPublished: null,
                ct: ct);
        }

        await repository.SaveChangesAsync(ct);

        return LifecycleSuccess(article, revision);
    }

    // ---------- Update and save ----------

    private async Task<AdminBlogDraftResult>
        UpdateAndSaveAsync(
            int articleId,
            AdminBlogDraftRequest content,
            bool publishing,
            CancellationToken ct)
    {
        var article =
            await repository.GetArticleForUpdateAsync(
                articleId, ct);

        if (article is null)
        {
            return AdminBlogDraftResult.Fail(
                "not_found");
        }

        // Load draft metadata only. The content replacement
        // helper must not encounter tracked draft blocks.
        var draft =
            await repository
                .GetRevisionMetadataForUpdateAsync(
                    articleId,
                    BlogRevisionState.Draft,
                    ct);

        var published =
            await repository.GetRevisionForUpdateAsync(
                articleId,
                BlogRevisionState.Published,
                ct);

        var baseline = draft ?? published;

        if (baseline is null ||
            !BlogRevisionVersion.Matches(
                baseline,
                content.Version))
        {
            return AdminBlogDraftResult.Fail(
                "draft_changed");
        }

        // Existing generated photographs can be reused
        // when their source, format and crop are unchanged.

        var referenceErrors =
            await ValidateDraftReferencesAsync(
                articleId,
                content,
                publishing,
                ct);

        if (referenceErrors.Count != 0)
        {
            return AdminBlogDraftResult.Invalid(
                referenceErrors);
        }

        // Everything above this point is read-only.
        // Do not return an ordinary failure result after
        // starting writes: exceptions must roll back
        // the transaction if a subsequent write fails.

        var previousUpdate =
            published is not null &&
            published.UpdatedAt > baseline.UpdatedAt
                ? published.UpdatedAt
                : baseline.UpdatedAt;

        var now = BlogRevisionVersion.Next(
            previousUpdate);

        var creatingDraft = draft is null;

        if (creatingDraft)
        {
            draft = new BlogArticleRevision
            {
                ArticleId = articleId,
                State = BlogRevisionState.Draft,
                CreatedAt = now
            };

            repository.AddRevision(draft);
        }

        var target = draft!;

        ApplyRevisionMetadata(
            target,
            content,
            now);

        // Preserve optimistic concurrency checking
        // before clearing the previous draft content.
        await repository.SaveChangesAsync(ct);

        if (!creatingDraft)
        {
            await repository.ClearRevisionContentAsync(
                target.Id,
                ct);
        }

        AddDraftContent(target, content);

        if (publishing)
        {
            await PreparePublicationImagesAsync(
                target,
                published,
                ct);
        }

        await repository.SaveChangesAsync(ct);

        // The replacement revision is complete.
        //
        // Remove the previous published revision before
        // changing state to avoid the unique constraint
        // on ArticleId and State.
        if (published is not null)
        {
            repository.RemoveRevision(published);

            await repository.SaveChangesAsync(ct);
        }

        if (publishing)
        {
            target.State =
                BlogRevisionState.Published;

            // Preserve the publication date while
            // updating an already published article.
            article.PublishedAt ??= now;
        }
        else
        {
            target.State =
                BlogRevisionState.Draft;

            article.PublishedAt = null;
            article.IsFeatured = false;
        }

        await repository.SaveChangesAsync(ct);

        return LifecycleSuccess(article, target);
    }

    // ---------- Shared revision metadata ----------

    private static void ApplyRevisionMetadata(
        BlogArticleRevision revision,
        AdminBlogDraftRequest content,
        DateTime now)
    {
        revision.Title =
            content.Title?.Trim() ?? "";

        revision.ShortDescription =
            content.ShortDescription?.Trim() ?? "";

        revision.CategoryId =
            content.CategoryId;

        revision.SeoTitle =
            OptionalText(content.SeoTitle);

        revision.SeoDescription =
            OptionalText(content.SeoDescription);

        revision.ReadingMinutes =
            BlogContentValidator
                .CalculateReadingMinutes(content);

        revision.UpdatedAt = now;
    }
}
