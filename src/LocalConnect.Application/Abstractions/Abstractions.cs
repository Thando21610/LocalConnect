using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;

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
