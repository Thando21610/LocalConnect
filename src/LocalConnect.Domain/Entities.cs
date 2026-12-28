namespace LocalConnect.Domain;

public enum UserRole { Customer, BusinessOwner, Admin }

public enum BusinessStatus { Pending, Verified, Rejected, Suspended }

public enum ItemType { Service, Product }

public enum EnquiryStatus { New, InProgress, Quoted, Closed }

public enum QuoteStatus { Draft, Sent, Accepted, Declined, Expired }

public enum ReportStatus { Open, Resolved, Dismissed }

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    public string? Phone { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public bool IsSuspended { get; set; }
    public int FailedSignIns { get; set; }
    public DateTime? LockedUntil { get; set; }
    /// <summary>Soft delete. A deleted account is also suspended and keeps its history.</summary>
    public DateTime? DeletedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    /// <summary>All tokens rotated from one sign-in share a family; reuse revokes the family.</summary>
    public Guid FamilyId { get; set; }
    public required string TokenHash { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

public sealed class Category
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Business
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public required string City { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? OpeningHours { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Soft delete. Enquiries and quotations keep pointing at the listing.</summary>
    public DateTime? ArchivedAt { get; set; }
    public BusinessStatus Status { get; set; }
    public string? StatusReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class CatalogueItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public ItemType Type { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public decimal? Price { get; set; }
    public string? Unit { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class Enquiry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public Business? Business { get; set; }
    public Guid CustomerId { get; set; }
    public User? Customer { get; set; }
    public Guid? ItemId { get; set; }
    public required string Subject { get; set; }
    public EnquiryStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<EnquiryMessage> Messages { get; set; } = [];
}

public sealed class EnquiryMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EnquiryId { get; set; }
    public Guid SenderId { get; set; }
    public required string Body { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class Quote
{
    public const string DefaultCurrency = "ZAR";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EnquiryId { get; set; }
    public Enquiry? Enquiry { get; set; }
    public Guid BusinessId { get; set; }
    public Guid CustomerId { get; set; }
    public QuoteStatus Status { get; set; }
    public string Currency { get; set; } = DefaultCurrency;
    public decimal Total { get; private set; }
    public DateTime ValidUntil { get; set; }
    public string? Notes { get; set; }
    public string? ResponseComment { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? RespondedAt { get; set; }
    public List<QuoteLine> Lines { get; set; } = [];

    public void ReplaceLines(IEnumerable<QuoteLine> lines)
    {
        Lines.Clear();
        var position = 0;
        foreach (var line in lines)
        {
            line.Position = position++;
            Lines.Add(line);
        }

        Total = Lines.Sum(l => l.LineTotal);
    }

    /// <summary>A sent quote past its validity date reads as expired without a background job.</summary>
    public QuoteStatus EffectiveStatus(DateTime now) =>
        Status == QuoteStatus.Sent && ValidUntil < now ? QuoteStatus.Expired : Status;
}

public sealed class QuoteLine
{
    public Guid Id { get; set; }
    public Guid QuoteId { get; set; }
    public int Position { get; set; }
    public required string Description { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal => Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
}

public sealed class Favourite
{
    public Guid UserId { get; set; }
    public Guid BusinessId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ModerationReport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public Guid ReporterId { get; set; }
    public required string Reason { get; set; }
    public ReportStatus Status { get; set; }
    public string? Resolution { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
}

public sealed class AuditEvent
{
    public long Id { get; set; }
    public Guid ActorId { get; set; }
    public required string Action { get; set; }
    public required string TargetType { get; set; }
    public required string TargetId { get; set; }
    public string? Detail { get; set; }
    public DateTime CreatedAt { get; set; }
}

public enum PaymentStatus { AwaitingProof, PendingReview, Approved, Rejected, Cancelled }

/// <summary>Created by an administrator; no plan or price is seeded.</summary>
public sealed class SubscriptionPlan
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public decimal PriceZar { get; set; }
    public int PeriodDays { get; set; }
    /// <summary>Catalogue items allowed; null means unlimited.</summary>
    public int? MaxCatalogueItems { get; set; }
    public bool Featured { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Single row of administrator-entered EFT details. Empty until configured.</summary>
public sealed class BillingSettings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public string? AccountName { get; set; }
    public string? BankName { get; set; }
    public string? AccountNumber { get; set; }
    public string? BranchCode { get; set; }
    public string? Instructions { get; set; }
    /// <summary>Catalogue items a business without a paid plan may list; null means unlimited.</summary>
    public int? FreeItemLimit { get; set; }
    public DateTime UpdatedAt { get; set; }

    public bool IsConfigured => AccountName is not null && BankName is not null && AccountNumber is not null && BranchCode is not null;
}

/// <summary>One manual EFT. Plan terms are copied so later plan edits do not change what was bought.</summary>
public sealed class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public int PlanId { get; set; }
    public required string Reference { get; set; }
    public required string PlanName { get; set; }
    public decimal AmountZar { get; set; }
    public int PeriodDays { get; set; }
    public int? MaxCatalogueItems { get; set; }
    public bool Featured { get; set; }
    public PaymentStatus Status { get; set; }
    public string? ProofFileName { get; set; }
    public string? ProofContentType { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    public string? ReviewNote { get; set; }
}

/// <summary>Kept apart from <see cref="Payment"/> so listings never load file contents.</summary>
public sealed class PaymentProof
{
    public Guid PaymentId { get; set; }
    public required byte[] Content { get; set; }
}

/// <summary>Entitlement created only when an administrator confirms a payment.</summary>
public sealed class Subscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BusinessId { get; set; }
    public int PlanId { get; set; }
    public Guid PaymentId { get; set; }
    public required string PlanName { get; set; }
    public int? MaxCatalogueItems { get; set; }
    public bool Featured { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
}
