using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using EmmaLykkeMadBlog.Infrastructure.Models;

namespace EmmaLykkeMadBlog.Infrastructure;

public partial class EmmaLykkeMadDbContext : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>
{
    public EmmaLykkeMadDbContext(DbContextOptions<EmmaLykkeMadDbContext> options) : base(options)
    {
        
    }

        public virtual DbSet<Recipe> Recipe { get; set; } = null!;

        public virtual DbSet<BlogArticle> BlogArticle { get; set; } = null!;
        public virtual DbSet<BlogArticleRevision> BlogArticleRevision { get; set; } = null!;
        public virtual DbSet<BlogCategory> BlogCategory { get; set; } = null!;
        public virtual DbSet<BlogContentBlock> BlogContentBlock { get; set; } = null!;
        public virtual DbSet<BlogImageSource> BlogImageSource { get; set; } = null!;
        public virtual DbSet<BlogImage> BlogImage { get; set; } = null!;
        public virtual DbSet<RecipeImage> RecipeImage { get; set; } = null!;
        public virtual DbSet<Category> Category { get; set; } = null!;
        public virtual DbSet<Tag> Tag { get; set; } = null!;
        public virtual DbSet<RecipeTag> RecipeTag { get; set; } = null!;
        public virtual DbSet<RecipeReference> RecipeReference { get; set; } = null!;
        public virtual DbSet<RecipeExternalReference> RecipeExternalReference { get; set; } = null!;
        public virtual DbSet<RecipeArticleReference> RecipeArticleReference { get; set; } = null!;
        public virtual DbSet<RecipeIngredient> RecipeIngredient { get; set; } = null!;
        public virtual DbSet<RecipeStep> RecipeStep { get; set; } = null!;
        public virtual DbSet<RecipeTip> RecipeTip { get; set; } = null!;
        public virtual DbSet<RecipeFavorite> RecipeFavorite { get; set; } = null!;
        public virtual DbSet<RecipeViewDaily> RecipeViewDaily { get; set; } = null!;
        public virtual DbSet<BlogViewDaily> BlogViewDaily { get; set; } = null!;
        public virtual DbSet<SiteVisitDaily> SiteVisitDaily { get; set; } = null!;
        public virtual DbSet<CrawlerVisitDaily> CrawlerVisitDaily { get; set; } = null!;
        public virtual DbSet<PopularRecipe> PopularRecipe { get; set; } = null!;
        public virtual DbSet<WebsiteSettings> WebsiteSettings { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<BlogCategory>()
            .ToTable("blog_category", table =>
                table.HasCheckConstraint(
                    "CK_blog_category_sort_order",
                    "sort_order >= 0"));

        modelBuilder.Entity<BlogArticleRevision>(entity =>
        {
            entity.ToTable("blog_article_revision", table =>
            {
                table.HasCheckConstraint(
                    "CK_blog_revision_state",
                    "state IN (0, 1)");

                table.HasCheckConstraint(
                    "CK_blog_revision_reading_minutes",
                    "reading_minutes >= 0");
            });

            entity.HasOne(x => x.Article)
                .WithMany(x => x.Revisions)
                .HasForeignKey(x => x.ArticleId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Category)
                .WithMany()
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BlogContentBlock>(entity =>
        {
            entity.ToTable("blog_content_block", table =>
            {
                table.HasCheckConstraint(
                    "CK_blog_block_sort_order",
                    "sort_order >= 0");

                table.HasCheckConstraint(
                    "CK_blog_block_type",
                    "block_type BETWEEN 1 AND 11");

                table.HasCheckConstraint(
                    "CK_blog_block_reference",
                    "(recipe_id IS NULL OR block_type = 6) AND " +
                    "(referenced_article_id IS NULL OR block_type = 7)");

                table.HasCheckConstraint(
                    "CK_blog_block_content",
                    "jsonb_typeof(content_json) = 'object'");
            });

            entity.HasAlternateKey(x => new
            {
                x.RevisionId,
                x.Id
            });

            entity.HasOne(x => x.Revision)
                .WithMany(x => x.Blocks)
                .HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Recipe)
                .WithMany()
                .HasForeignKey(x => x.RecipeId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(x => x.ReferencedArticle)
                .WithMany()
                .HasForeignKey(x => x.ReferencedArticleId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<BlogImageSource>()
            .ToTable("blog_image_source", table =>
                table.HasCheckConstraint(
                    "CK_blog_source_dimensions",
                    "width > 0 AND height > 0 AND " +
                    "CAST(width AS bigint) * height <= 100000000"));

        modelBuilder.Entity<BlogImage>(entity =>
        {
            entity.ToTable("blog_image", table =>
            {
                table.HasCheckConstraint(
                    "CK_blog_image_sort_order",
                    "sort_order >= 0");

                table.HasCheckConstraint(
                    "CK_blog_image_format",
                    "format BETWEEN 1 AND 4");

                table.HasCheckConstraint(
                    "CK_blog_image_crop",
                    "crop_center_x BETWEEN 0 AND 1 AND " +
                    "crop_center_y BETWEEN 0 AND 1 AND " +
                    "crop_zoom BETWEEN 1 AND 4");

                table.HasCheckConstraint(
                    "CK_blog_cover_sort_order",
                    "block_id IS NOT NULL OR sort_order = 0");
            });

            // Only one cover photograph per revision.
            entity.HasIndex(x => x.RevisionId)
                .IsUnique()
                .HasFilter("block_id IS NULL");

            entity.HasOne(x => x.Revision)
                .WithMany(x => x.Images)
                .HasForeignKey(x => x.RevisionId)
                .OnDelete(DeleteBehavior.Cascade);

            // An image cannot belong to a block in another revision.
            entity.HasOne(x => x.Block)
                .WithMany(x => x.Images)
                .HasForeignKey(x => new
                {
                    x.RevisionId,
                    x.BlockId
                })
                .HasPrincipalKey(x => new
                {
                    x.RevisionId,
                    x.Id
                })
                .OnDelete(DeleteBehavior.Cascade);

            // A shared original cannot be removed while in use.
            entity.HasOne(x => x.SourceImage)
                .WithMany()
                .HasForeignKey(x => x.SourceImageId)
                .OnDelete(DeleteBehavior.Restrict);
        });


        modelBuilder.Entity<Category>()
            .ToTable("category", table =>
                table.HasCheckConstraint(
                    "CK_category_sort_order",
                    "sort_order >= 0"));

        modelBuilder.Entity<Recipe>()
            .HasOne(r => r.Category)
            .WithMany(c => c.Recipes)
            .HasForeignKey(r => r.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<WebsiteSettings>()
            .ToTable("website_settings", table =>
                table.HasCheckConstraint(
                    "CK_website_settings_singleton",
                    "id = 1"));

        modelBuilder.Entity<RecipeTip>()
            .ToTable("recipe_tip", table =>
                table.HasCheckConstraint(
                    "CK_recipe_tip_sort_order",
                    "sort_order >= 0 AND sort_order < 20"));

        modelBuilder.Entity<RecipeImage>()
            .ToTable("recipe_image", table =>
                table.HasCheckConstraint(
                    "CK_recipe_image_sort_order",
                    "sort_order >= 0 AND sort_order < 10"));

        modelBuilder.Entity<RecipeExternalReference>(entity =>
        {
            entity.ToTable("recipe_external_reference", table =>
            {
                table.HasCheckConstraint(
                    "CK_recipe_external_reference_sort_order",
                    "sort_order >= 0 AND sort_order < 5");

                table.HasCheckConstraint(
                    "CK_recipe_external_reference_duration",
                    "duration_minutes >= 1 AND duration_minutes <= 2880");

                table.HasCheckConstraint(
                    "CK_recipe_external_reference_title",
                    "length(btrim(title)) > 0");

                table.HasCheckConstraint(
                    "CK_recipe_external_reference_url",
                    "length(btrim(url)) > 0");
            });

            entity.HasKey(reference => reference.Id);

            entity.HasOne(reference => reference.Recipe)
                .WithMany(recipe => recipe.ExternalReferences)
                .HasForeignKey(reference => reference.RecipeId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(reference => new
            {
                reference.RecipeId,
                reference.SortOrder
            })
            .IsUnique();
        });

        modelBuilder.Entity<RecipeArticleReference>(entity =>
        {
            entity.ToTable("recipe_article_reference", table =>
            {
                table.HasCheckConstraint(
                    "CK_recipe_article_reference_sort_order",
                    "sort_order >= 0");
            });

            entity.HasKey(reference => new
            {
                reference.RecipeId,
                reference.ReferencedArticleId
            });

            entity.HasOne(reference => reference.Recipe)
                .WithMany(recipe => recipe.ArticleReferences)
                .HasForeignKey(reference => reference.RecipeId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(reference => reference.ReferencedArticle)
                .WithMany()
                .HasForeignKey(reference => reference.ReferencedArticleId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(reference =>
                reference.ReferencedArticleId);

            entity.HasIndex(reference => new
            {
                reference.RecipeId,
                reference.SortOrder
            });
        });

        modelBuilder.Entity<RecipeReference>(entity =>
        {
            entity.ToTable("recipe_reference", table =>
            {
                table.HasCheckConstraint(
                    "CK_recipe_reference_not_self",
                    "recipe_id <> referenced_recipe_id");

                table.HasCheckConstraint(
                    "CK_recipe_reference_sort_order",
                    "sort_order >= 0");
            });

            entity.HasKey(reference => new
            {
                reference.RecipeId,
                reference.ReferencedRecipeId
            });

            entity.HasOne(reference => reference.Recipe)
                .WithMany(recipe => recipe.References)
                .HasForeignKey(reference => reference.RecipeId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(reference => reference.ReferencedRecipe)
                .WithMany(recipe => recipe.IncomingReferences)
                .HasForeignKey(reference => reference.ReferencedRecipeId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(reference =>
                reference.ReferencedRecipeId);

            entity.HasIndex(reference => new
            {
                reference.RecipeId,
                reference.SortOrder
            });
        });

        modelBuilder.Entity<Recipe>()
            .Property(r => r.UpdatedAt)
            .IsConcurrencyToken();

        // Identity tables get snake_case names. Only these entities are touched,
        // so the existing recipe tables are not affected.
        modelBuilder.Entity<AppUser>().ToTable("app_user");
        modelBuilder.Entity<IdentityRole<Guid>>().ToTable("app_role");
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("app_user_role");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("app_user_claim");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("app_user_login");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("app_user_token");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("app_role_claim");

        var identityTypes = new[]
        {
            typeof(AppUser), typeof(IdentityRole<Guid>), typeof(IdentityUserRole<Guid>),
            typeof(IdentityUserClaim<Guid>), typeof(IdentityUserLogin<Guid>),
            typeof(IdentityUserToken<Guid>), typeof(IdentityRoleClaim<Guid>)
        };

        foreach (var entity in modelBuilder.Model.GetEntityTypes()
                     .Where(e => identityTypes.Contains(e.ClrType)))
        {
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(
                    Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
            }
        }
    }
}
