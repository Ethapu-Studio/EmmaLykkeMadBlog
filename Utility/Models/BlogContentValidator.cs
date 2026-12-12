using System.Text.RegularExpressions;

namespace EmmaLykkeMadBlog.Utility.Models;

public static class BlogContentValidator
{
    public static IReadOnlyDictionary<string, string[]> Validate(
        AdminBlogDraftRequest? request,
        bool publishing = false)
    {
        var errors = new Dictionary<string, string[]>();

        void Error(string field, string code)
        {
            errors.TryAdd(field, [code]);
        }

        bool ValidText(string? value, int maximum) =>
            value is null ||
            (value.Length <= maximum &&
             !value.Any(c => char.IsControl(c) &&
                 c != '\n' && c != '\r' && c != '\t'));

        void Text(
            string? value,
            int maximum,
            string field,
            bool required = false)
        {
            if (!ValidText(value, maximum))
                Error(field, "invalid_text");
            else if (required && string.IsNullOrWhiteSpace(value))
                Error(field, "required");
        }

        if (request is null)
        {
            Error("Article", "required");
            return errors;
        }

        Text(request.Title,
            BlogRules.MaxTitleLength, "Title", publishing);

        Text(request.ShortDescription,
            BlogRules.MaxDescriptionLength,
            "ShortDescription", publishing);

        Text(request.SeoTitle,
            BlogRules.MaxTitleLength, "SeoTitle");

        Text(request.SeoDescription,
            BlogRules.MaxDescriptionLength, "SeoDescription");

        if (request.Version is { Length: > 128 })
            Error("Version", "invalid_version");

        if (request.CategoryId is <= 0)
            Error("CategoryId", "invalid_category");

        if (publishing && request.CategoryId is null)
            Error("CategoryId", "required");

        var imageCount = 0;
        long textLength = 0;
        var hasContent = false;

        void Image(BlogImageRequest? image, string field)
        {
            imageCount++;

            if (image is null)
            {
                Error(field, "invalid_image");
                return;
            }

            if (image.SourceImageId == Guid.Empty)
                Error(field + ".SourceImageId", "invalid_image");

            if (!Enum.IsDefined(image.Format))
                Error(field + ".Format", "invalid_format");

            if (image.Crop is null || !image.Crop.IsValid())
                Error(field + ".Crop", "invalid_crop");

            Text(image.ImageAlt,
                BlogRules.MaxAltLength,
                field + ".ImageAlt", publishing);

            Text(image.Caption,
                BlogRules.MaxCaptionLength,
                field + ".Caption");

            textLength += image.Caption?.Length ?? 0;
        }

        if (request.CoverImage is not null)
            Image(request.CoverImage, "CoverImage");

        if (request.Blocks is null ||
            request.Blocks.Count > BlogRules.MaxBlocks)
        {
            Error("Blocks", "invalid_count");
            return errors;
        }

        for (var i = 0; i < request.Blocks.Count; i++)
        {
            var block = request.Blocks[i];
            var field = $"Blocks[{i}]";

            if (block is null ||
                !Enum.IsDefined(block.Type) ||
                block.Content is null)
            {
                Error(field, "invalid_block");
                continue;
            }

            var content = block.Content;

            if (content.Version != BlogRules.ContentVersion)
                Error(field, "invalid_content_version");

            if (content.HeadingLevel is not (2 or 3) ||
                !Enum.IsDefined(content.Alignment) ||
                !Enum.IsDefined(content.ImagePosition) ||
                !Enum.IsDefined(content.ColumnRatio) ||
                !Enum.IsDefined(content.ImageWidth))
            {
                Error(field, "invalid_layout");
            }

            Text(content.Heading, BlogRules.MaxTitleLength,
                field + ".Heading",
                publishing && block.Type == BlogBlockType.Heading);

            textLength += content.Heading?.Length ?? 0;

            if (block.RecipeId is <= 0 ||
                block.ReferencedArticleId is <= 0)
            {
                Error(field, "invalid_reference");
            }

            if (block.RecipeId.HasValue &&
                block.Type != BlogBlockType.Recipe)
            {
                Error(field, "invalid_reference");
            }

            if (block.ReferencedArticleId.HasValue &&
                block.Type != BlogBlockType.Article)
            {
                Error(field, "invalid_reference");
            }

            if (publishing &&
                ((block.Type == BlogBlockType.Recipe &&
                    block.RecipeId is null) ||
                 (block.Type == BlogBlockType.Article &&
                    block.ReferencedArticleId is null)))
            {
                Error(field, "reference_required");
            }

            if (block.Images is null)
            {
                Error(field + ".Images", "invalid_images");
                continue;
            }

            var maxImages = block.Type switch
            {
                BlogBlockType.Image => 1,
                BlogBlockType.TextAndImage => 1,
                BlogBlockType.Gallery => 3,
                _ => 0
            };

            var minImages = block.Type switch
            {
                BlogBlockType.Image => 1,
                BlogBlockType.TextAndImage => 1,
                BlogBlockType.Gallery => 2,
                _ => 0
            };

            if (block.Images.Count > maxImages ||
                (publishing && block.Images.Count < minImages))
            {
                Error(field + ".Images", "invalid_count");
            }
            else
            {
                for (var j = 0; j < block.Images.Count; j++)
                    Image(block.Images[j], $"{field}.Images[{j}]");
            }

            var acceptsParagraphs = block.Type is
                BlogBlockType.Text or
                BlogBlockType.TextAndImage or
                BlogBlockType.Highlight;

            var blockHasText = false;

            if (content.Paragraphs is null ||
                content.Paragraphs.Count >
                    BlogRules.MaxParagraphsPerBlock ||
                (!acceptsParagraphs && content.Paragraphs.Count > 0))
            {
                Error(field + ".Paragraphs", "invalid_paragraphs");
            }
            else
            {
                foreach (var paragraph in content.Paragraphs)
                {
                    if (paragraph is null ||
                        !Enum.IsDefined(paragraph.Type) ||
                        !Enum.IsDefined(paragraph.Alignment) ||
                        paragraph.Runs is null ||
                        paragraph.Runs.Count >
                            BlogRules.MaxRunsPerParagraph)
                    {
                        Error(field + ".Paragraphs", "invalid_paragraph");
                        continue;
                    }

                    foreach (var run in paragraph.Runs)
                    {
                        if (run is null)
                        {
                            Error(field + ".Paragraphs", "invalid_text");
                            continue;
                        }

                        Text(run.Text, BlogRules.MaxRunLength,
                            field + ".Paragraphs");

                        if (!string.IsNullOrWhiteSpace(run.Text))
                            blockHasText = true;

                        textLength += run.Text?.Length ?? 0;

                        if (!string.IsNullOrEmpty(run.Link) &&
                            !IsSafeLink(run.Link))
                        {
                            Error(field + ".Paragraphs", "invalid_url");
                        }
                    }
                }
            }

            if (publishing && acceptsParagraphs && !blockHasText)
                Error(field + ".Paragraphs", "required");

            if (blockHasText)
                hasContent = true;

            if (content.Table is not null)
            {
                var table = content.Table;

                if (block.Type != BlogBlockType.Table ||
                    table.Headers is null ||
                    table.Rows is null ||
                    table.Headers.Count < 1 ||
                    table.Headers.Count > BlogRules.MaxTableColumns ||
                    table.Rows.Count > BlogRules.MaxTableRows ||
                    (publishing && table.Rows.Count == 0))
                {
                    Error(field + ".Table", "invalid_table");
                }
                else
                {
                    foreach (var header in table.Headers)
                    {
                        Text(header, BlogRules.MaxTableCellLength,
                            field + ".Table", publishing);

                        textLength += header?.Length ?? 0;
                    }

                    foreach (var row in table.Rows)
                    {
                        if (row is null ||
                            row.Count != table.Headers.Count)
                        {
                            Error(field + ".Table", "invalid_row");
                            continue;
                        }

                        foreach (var cell in row)
                        {
                            Text(cell, BlogRules.MaxTableCellLength,
                                field + ".Table");

                            textLength += cell?.Length ?? 0;
                        }
                    }

                    Text(table.Caption,
                        BlogRules.MaxCaptionLength,
                        field + ".Table.Caption");

                    textLength += table.Caption?.Length ?? 0;
                }
            }
            else if (publishing && block.Type == BlogBlockType.Table)
            {
                Error(field + ".Table", "required");
            }

            if (content.Sources is null ||
                content.Sources.Count > BlogRules.MaxSourcesPerBlock ||
                (block.Type != BlogBlockType.Sources &&
                    content.Sources.Count > 0))
            {
                Error(field + ".Sources", "invalid_sources");
            }
            else
            {
                if (publishing &&
                    block.Type == BlogBlockType.Sources &&
                    content.Sources.Count == 0)
                {
                    Error(field + ".Sources", "required");
                }

                foreach (var source in content.Sources)
                {
                    if (source is null)
                    {
                        Error(field + ".Sources", "invalid_source");
                        continue;
                    }

                    Text(source.Title, 500,
                        field + ".Sources.Title", publishing);

                    Text(source.Author, 500,
                        field + ".Sources.Author");

                    Text(source.Publication, 500,
                        field + ".Sources.Publication");

                    if (source.Year is < 1 or > 9999)
                        Error(field + ".Sources.Year", "invalid_year");

                    if (!string.IsNullOrEmpty(source.Url) &&
                        !IsSafeLink(source.Url))
                    {
                        Error(field + ".Sources.Url", "invalid_url");
                    }

                    textLength += source.Title?.Length ?? 0;
                    textLength += source.Author?.Length ?? 0;
                    textLength += source.Publication?.Length ?? 0;
                }
            }

            if (textLength > BlogRules.MaxArticleTextLength)
            {
                Error("Blocks", "article_too_large");
                break;
            }

            if (imageCount > BlogRules.MaxImages)
            {
                Error("Images", "too_many");
                break;
            }
        }

        if (publishing && !hasContent)
            Error("Blocks", "content_required");

        return errors;
    }

    public static bool IsSafeLink(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value.Length > BlogRules.MaxUrlLength ||
            value.Any(char.IsControl) ||
            !string.Equals(value, value.Trim(),
                StringComparison.Ordinal))
        {
            return false;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps &&
            string.IsNullOrEmpty(uri.UserInfo) &&
            !string.IsNullOrWhiteSpace(uri.Host);
    }

    // Call only after successful validation.
    public static int CalculateReadingMinutes(
        AdminBlogDraftRequest request)
    {
        var words = 0;

        void Count(string? text)
        {
            if (!string.IsNullOrWhiteSpace(text))
                words += Regex.Matches(text, @"\S+").Count;
        }

        Count(request.Title);
        Count(request.ShortDescription);

        foreach (var block in request.Blocks)
        {
            Count(block.Content.Heading);

            foreach (var paragraph in block.Content.Paragraphs)
            {
                // Formatting boundaries must not split words.
                Count(string.Concat(
                    paragraph.Runs.Select(run => run.Text)));
            }

            foreach (var image in block.Images)
                Count(image.Caption);

            if (block.Content.Table is { } table)
            {
                Count(table.Caption);

                foreach (var header in table.Headers)
                    Count(header);

                foreach (var row in table.Rows)
                    foreach (var cell in row)
                        Count(cell);
            }
        }

        return Math.Max(1, (int)Math.Ceiling(
            words / (double)BlogRules.WordsPerMinute));
    }
}
