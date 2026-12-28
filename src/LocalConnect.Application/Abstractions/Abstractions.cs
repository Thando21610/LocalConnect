using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LocalConnect.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Category> Categories { get; }
    DbSet<Business> Businesses { get; }
    DbSet<CatalogueItem> CatalogueItems { get; }
    DbSet<Enquiry> Enquiries { get; }
    DbSet<EnquiryMessage> EnquiryMessages { get; }
    DbSet<Quote> Quotes { get; }
    DbSet<QuoteLine> QuoteLines { get; }
    DbSet<Favourite> Favourites { get; }
    DbSet<ModerationReport> Reports { get; }
    DbSet<AuditEvent> AuditEvents { get; }
    DbSet<SubscriptionPlan> Plans { get; }
    DbSet<BillingSettings> BillingSettings { get; }
    DbSet<Payment> Payments { get; }
    DbSet<PaymentProof> PaymentProofs { get; }
    DbSet<Subscription> Subscriptions { get; }

    /// <summary>Starts a transaction holding a database-wide advisory lock, for check-then-write rules.</summary>
    Task<IDbContextTransaction> BeginLockedAsync(long lockKey, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface ICredentialHasher
{
    string Hash(User user, string password);
    bool Verify(User user, string password);
}

public interface ITokenIssuer
{
    (string Token, DateTime ExpiresAt) CreateAccessToken(User user);
    string CreateRefreshToken();
    string HashRefreshToken(string token);
}

public static class LockKeys
{
    public const long AdminRoster = 7001;
    public const long Billing = 7002;
}

public sealed record AssistantCandidate(Guid Id, string Name, string Category, string City, string Description, IReadOnlyList<string> Items);

/// <summary>Ranks directory records for a question. It can only ever return ids it was given.</summary>
public interface IRecommender
{
    bool Enabled { get; }

    /// <returns>Matching candidate ids, best first; null when the provider could not answer.</returns>
    Task<IReadOnlyList<Guid>?> RankAsync(string question, IReadOnlyList<AssistantCandidate> candidates, CancellationToken cancellationToken);
}
