using Microsoft.EntityFrameworkCore;
using NutritionApi.Data.Entities;

namespace NutritionApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<AuthIdentity> AuthIdentities => Set<AuthIdentity>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<Goal> Goals => Set<Goal>();
    public DbSet<HealthIntegration> HealthIntegrations => Set<HealthIntegration>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductPhoto> ProductPhotos => Set<ProductPhoto>();
    public DbSet<AiJob> AiJobs => Set<AiJob>();
    public DbSet<DiaryEntry> DiaryEntries => Set<DiaryEntry>();
    public DbSet<DiaryItem> DiaryItems => Set<DiaryItem>();
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<RecipeItem> RecipeItems => Set<RecipeItem>();
    public DbSet<MealPlan> MealPlans => Set<MealPlan>();
    public DbSet<MealPlanItem> MealPlanItems => Set<MealPlanItem>();
    public DbSet<GroceryList> GroceryLists => Set<GroceryList>();
    public DbSet<GroceryItem> GroceryItems => Set<GroceryItem>();
    public DbSet<WeightEntry> WeightEntries => Set<WeightEntry>();
    public DbSet<ActivityEntry> ActivityEntries => Set<ActivityEntry>();
    public DbSet<Export> Exports => Set<Export>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);

        // ---- User ----
        mb.Entity<User>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasColumnType("citext");
            e.HasIndex(x => x.Email).IsUnique().HasFilter("\"Email\" IS NOT NULL");
            e.HasIndex(x => x.Phone).IsUnique().HasFilter("\"Phone\" IS NOT NULL");
            // soft-delete handled manually (DeletedAt) so includes/joins behave predictably
        });

        mb.Entity<AuthIdentity>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany(x => x.AuthIdentities).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Provider).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.Provider, x.Subject }).IsUnique();
        });

        mb.Entity<RefreshToken>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany(x => x.RefreshTokens).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.TokenHash).IsUnique();
        });

        // ---- Profile / Goals ----
        mb.Entity<UserProfile>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasOne(x => x.User).WithOne(x => x.Profile).HasForeignKey<UserProfile>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Sex).HasConversion<string>();
            e.Property(x => x.ActivityLevel).HasConversion<string>();
            e.Property(x => x.Units).HasConversion<string>();
        });

        mb.Entity<Goal>(e =>
        {
            e.HasKey(x => new { x.UserId, x.EffectiveFrom });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // ---- Integrations ----
        mb.Entity<HealthIntegration>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Channel).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.HasIndex(x => new { x.UserId, x.Provider }).IsUnique();
        });

        // ---- Products ----
        mb.Entity<Product>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Source).HasConversion<string>();
            e.HasIndex(x => x.Barcode).IsUnique().HasFilter("\"Barcode\" IS NOT NULL");
            e.OwnsOne(x => x.Nutrients, n => n.ToJson());
        });

        mb.Entity<ProductPhoto>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Product).WithMany(x => x.Photos).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.OcrStatus).HasConversion<string>();
            e.Property(x => x.OcrResult).HasColumnType("jsonb");
        });

        // ---- AI jobs ----
        mb.Entity<AiJob>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Type).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Input).HasColumnType("jsonb");
            e.Property(x => x.Result).HasColumnType("jsonb");
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        // ---- Diary ----
        mb.Entity<DiaryEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.MealType).HasConversion<string>();
            e.HasIndex(x => new { x.UserId, x.ClientId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.EatenAt });
        });

        mb.Entity<DiaryItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Entry).WithMany(x => x.Items).HasForeignKey(x => x.EntryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Recipe).WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.SetNull);
        });

        // ---- Recipes ----
        mb.Entity<Recipe>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Total).HasColumnType("jsonb");
            e.Property(x => x.PerServing).HasColumnType("jsonb");
        });

        mb.Entity<RecipeItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Recipe).WithMany(x => x.Items).HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
        });

        // ---- Meal plans ----
        mb.Entity<MealPlan>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<MealPlanItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Plan).WithMany(x => x.Items).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Recipe).WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.MealType).HasConversion<string>();
        });

        // ---- Grocery ----
        mb.Entity<GroceryList>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<GroceryItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.List).WithMany(x => x.Items).HasForeignKey(x => x.ListId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
        });

        // ---- Health ----
        mb.Entity<WeightEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Source).HasConversion<string>();
            e.HasIndex(x => new { x.UserId, x.ClientId }).IsUnique().HasFilter("\"ClientId\" IS NOT NULL");
            e.HasIndex(x => new { x.UserId, x.MeasuredAt });
        });

        mb.Entity<ActivityEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Source).HasConversion<string>();
            e.HasIndex(x => new { x.Source, x.ExternalId }).IsUnique().HasFilter("\"ExternalId\" IS NOT NULL");
            e.HasIndex(x => new { x.UserId, x.StartedAt });
        });

        // ---- Export / Audit ----
        mb.Entity<Export>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Status).HasConversion<string>();
        });

        mb.Entity<AuditLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.At });
        });
    }
}
