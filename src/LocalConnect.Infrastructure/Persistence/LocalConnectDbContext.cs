using LocalConnect.Application.Abstractions;
using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LocalConnect.Infrastructure.Persistence;

public sealed class LocalConnectDbContext(DbContextOptions<LocalConnectDbContext> options) : DbContext(options), IAppDbContext
{
    public const string Schema = "localconnect";

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<CatalogueItem> CatalogueItems => Set<CatalogueItem>();
    public DbSet<Enquiry> Enquiries => Set<Enquiry>();
    public DbSet<EnquiryMessage> EnquiryMessages => Set<EnquiryMessage>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<QuoteLine> QuoteLines => Set<QuoteLine>();
    public DbSet<Favourite> Favourites => Set<Favourite>();
    public DbSet<ModerationReport> Reports => Set<ModerationReport>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<SubscriptionPlan> Plans => Set<SubscriptionPlan>();
    public DbSet<BillingSettings> BillingSettings => Set<BillingSettings>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentProof> PaymentProofs => Set<PaymentProof>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    public async Task<IDbContextTransaction> BeginLockedAsync(long lockKey, CancellationToken cancellationToken = default)
    {
        var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({lockKey})", cancellationToken);
        return transaction;
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<decimal>().HavePrecision(14, 2);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.Email).HasMaxLength(254);
            e.Property(u => u.DisplayName).HasMaxLength(80);
            e.Property(u => u.Phone).HasMaxLength(30);
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.HasIndex(t => t.FamilyId);
            e.Property(t => t.TokenHash).HasMaxLength(64);
            e.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Category>(e =>
        {
            e.HasIndex(c => c.Slug).IsUnique();
            e.Property(c => c.Name).HasMaxLength(60);
            e.Property(c => c.Slug).HasMaxLength(60);
            // Reference data, not marketplace data. Ids from 100 are left for administrators.
            e.Property(c => c.Id).HasIdentityOptions(startValue: 100);
            e.HasData(
                new Category { Id = 1, Name = "Food & dining", Slug = "food-dining" },
                new Category { Id = 2, Name = "Home services", Slug = "home-services" },
                new Category { Id = 3, Name = "Health & care", Slug = "health-care" },
                new Category { Id = 4, Name = "Transport", Slug = "transport" },
                new Category { Id = 5, Name = "Shopping", Slug = "shopping" },
                new Category { Id = 6, Name = "Education", Slug = "education" },
                new Category { Id = 7, Name = "Beauty & wellness", Slug = "beauty-wellness" },
                new Category { Id = 8, Name = "Professional services", Slug = "professional-services" });
        });

        modelBuilder.Entity<Business>(e =>
        {
            e.HasIndex(b => b.OwnerId).IsUnique();
            e.HasIndex(b => new { b.Status, b.CategoryId });
            e.HasIndex(b => new { b.Latitude, b.Longitude });
            e.Property(b => b.Name).HasMaxLength(120);
            e.Property(b => b.Description).HasMaxLength(2000);
            e.Property(b => b.City).HasMaxLength(80);
            e.Property(b => b.Address).HasMaxLength(200);
            e.Property(b => b.Phone).HasMaxLength(30);
            e.Property(b => b.Email).HasMaxLength(254);
            e.Property(b => b.Website).HasMaxLength(200);
            e.Property(b => b.OpeningHours).HasMaxLength(300);
            e.Property(b => b.StatusReason).HasMaxLength(1000);
            e.HasOne<User>().WithMany().HasForeignKey(b => b.OwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(b => b.Category).WithMany().HasForeignKey(b => b.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CatalogueItem>(e =>
        {
            e.Property(i => i.Name).HasMaxLength(120);
            e.Property(i => i.Description).HasMaxLength(2000);
            e.Property(i => i.Unit).HasMaxLength(30);
            e.HasOne<Business>().WithMany().HasForeignKey(i => i.BusinessId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Enquiry>(e =>
        {
            e.Property(x => x.Subject).HasMaxLength(150);
            e.HasIndex(x => x.CustomerId);
            e.HasIndex(x => new { x.BusinessId, x.Status });
            e.HasOne(x => x.Business).WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CatalogueItem>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Messages).WithOne().HasForeignKey(m => m.EnquiryId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EnquiryMessage>(e =>
        {
            e.Property(m => m.Body).HasMaxLength(4100);
            e.HasOne<User>().WithMany().HasForeignKey(m => m.SenderId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Quote>(e =>
        {
            e.Property(q => q.Currency).HasMaxLength(3);
            e.Property(q => q.Notes).HasMaxLength(2000);
            e.Property(q => q.ResponseComment).HasMaxLength(1000);
            e.HasIndex(q => q.CustomerId);
            e.HasIndex(q => new { q.BusinessId, q.Status });
            e.HasOne(q => q.Enquiry).WithMany().HasForeignKey(q => q.EnquiryId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(q => q.Lines).WithOne().HasForeignKey(l => l.QuoteId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<QuoteLine>(e =>
        {
            e.Property(l => l.Description).HasMaxLength(200);
            e.Ignore(l => l.LineTotal);
        });

        modelBuilder.Entity<Favourite>(e =>
        {
            e.HasKey(f => new { f.UserId, f.BusinessId });
            e.HasOne<User>().WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Business>().WithMany().HasForeignKey(f => f.BusinessId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ModerationReport>(e =>
        {
            e.Property(r => r.Reason).HasMaxLength(1000);
            e.Property(r => r.Resolution).HasMaxLength(1000);
            e.HasOne<Business>().WithMany().HasForeignKey(r => r.BusinessId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(r => r.ReporterId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SubscriptionPlan>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(60);
            e.Property(p => p.Description).HasMaxLength(500);
            e.HasIndex(p => p.Name).IsUnique();
        });

        modelBuilder.Entity<BillingSettings>(e =>
        {
            e.Property(s => s.Id).ValueGeneratedNever();
            e.Property(s => s.AccountName).HasMaxLength(100);
            e.Property(s => s.BankName).HasMaxLength(60);
            e.Property(s => s.AccountNumber).HasMaxLength(34);
            e.Property(s => s.BranchCode).HasMaxLength(20);
            e.Property(s => s.Instructions).HasMaxLength(500);
            e.Ignore(s => s.IsConfigured);
        });

        modelBuilder.Entity<Payment>(e =>
        {
            e.HasIndex(p => p.Reference).IsUnique();
            e.HasIndex(p => new { p.BusinessId, p.Status });
            e.Property(p => p.Reference).HasMaxLength(20);
            e.Property(p => p.PlanName).HasMaxLength(60);
            e.Property(p => p.ProofFileName).HasMaxLength(120);
            e.Property(p => p.ProofContentType).HasMaxLength(40);
            e.Property(p => p.ReviewNote).HasMaxLength(1000);
            e.HasOne<Business>().WithMany().HasForeignKey(p => p.BusinessId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SubscriptionPlan>().WithMany().HasForeignKey(p => p.PlanId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PaymentProof>(e =>
        {
            e.HasKey(p => p.PaymentId);
            e.HasOne<Payment>().WithOne().HasForeignKey<PaymentProof>(p => p.PaymentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Subscription>(e =>
        {
            e.HasIndex(s => s.PaymentId).IsUnique();
            e.HasIndex(s => new { s.BusinessId, s.EndsAt });
            e.Property(s => s.PlanName).HasMaxLength(60);
            e.HasOne<Business>().WithMany().HasForeignKey(s => s.BusinessId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Payment>().WithOne().HasForeignKey<Subscription>(s => s.PaymentId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditEvent>(e =>
        {
            e.Property(a => a.Action).HasMaxLength(60);
            e.Property(a => a.TargetType).HasMaxLength(40);
            e.Property(a => a.TargetId).HasMaxLength(40);
            e.Property(a => a.Detail).HasMaxLength(1100);
        });
    }
}
