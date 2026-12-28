using LocalConnect.Domain;

namespace LocalConnect.Application;

public sealed record RegisterRequest(string Email, string Password, string DisplayName, string? Phone, string Role);
public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record UpdateProfileRequest(string DisplayName, string? Phone);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record UserDto(Guid Id, string Email, string DisplayName, string? Phone, UserRole Role, bool IsSuspended, DateTime CreatedAt, bool IsDeleted)
{
    public static UserDto From(User u) => new(u.Id, u.Email, u.DisplayName, u.Phone, u.Role, u.IsSuspended, u.CreatedAt, u.DeletedAt is not null);
}

public sealed record AuthResponse(string AccessToken, DateTime AccessTokenExpiresAt, string RefreshToken, UserDto User);

public sealed record CategoryDto(int Id, string Name, string Slug, bool IsActive, int? BusinessCount = null)
{
    public static CategoryDto From(Category c) => new(c.Id, c.Name, c.Slug, c.IsActive);
}

public sealed record CategoryRequest(string Name, bool IsActive = true);

public sealed record BusinessRequest(
    int CategoryId,
    string Name,
    string Description,
    string City,
    string? Address,
    string? Phone,
    string? Email,
    string? Website,
    string? OpeningHours,
    double? Latitude = null,
    double? Longitude = null);

public sealed record BusinessDto(
    Guid Id,
    int CategoryId,
    string Category,
    string Name,
    string Description,
    string City,
    string? Address,
    string? Phone,
    string? Email,
    string? Website,
    string? OpeningHours,
    BusinessStatus Status,
    string? StatusReason,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    double? Latitude,
    double? Longitude,
    bool IsArchived,
    bool Featured = false,
    double? DistanceKm = null)
{
    public static BusinessDto From(Business b, bool includeReason = true) => new(
        b.Id, b.CategoryId, b.Category?.Name ?? string.Empty, b.Name, b.Description, b.City, b.Address, b.Phone,
        b.Email, b.Website, b.OpeningHours, b.Status, includeReason ? b.StatusReason : null, b.CreatedAt, b.UpdatedAt,
        b.Latitude, b.Longitude, b.ArchivedAt is not null);
}

public sealed record NearbyRequest(
    double Latitude,
    double Longitude,
    double? RadiusKm,
    string? Q,
    int? CategoryId,
    string? Location,
    int? Page,
    int? PageSize);

public sealed record ItemRequest(ItemType Type, string Name, string? Description, decimal? Price, string? Unit, bool IsActive = true);

public sealed record ItemDto(Guid Id, ItemType Type, string Name, string? Description, decimal? Price, string? Unit, bool IsActive)
{
    public static ItemDto From(CatalogueItem i) => new(i.Id, i.Type, i.Name, i.Description, i.Price, i.Unit, i.IsActive);
}

public sealed record BusinessDetailDto(BusinessDto Business, IReadOnlyList<ItemDto> Items);

public sealed record CreateEnquiryRequest(Guid BusinessId, Guid? ItemId, string Subject, string Message);
public sealed record MessageRequest(string Body);
public sealed record EnquiryStatusRequest(EnquiryStatus Status);

public sealed record EnquirySummaryDto(
    Guid Id,
    Guid BusinessId,
    string BusinessName,
    string CustomerName,
    string Subject,
    EnquiryStatus Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record MessageDto(Guid Id, Guid SenderId, string SenderName, string Body, DateTime CreatedAt);

public sealed record EnquiryDetailDto(
    EnquirySummaryDto Enquiry,
    string? ItemName,
    IReadOnlyList<MessageDto> Messages,
    IReadOnlyList<QuoteDto> Quotes);

public sealed record QuoteLineRequest(string Description, decimal Quantity, decimal UnitPrice);
public sealed record QuoteRequest(Guid EnquiryId, IReadOnlyList<QuoteLineRequest> Lines, DateTime ValidUntil, string? Notes, bool Send);
public sealed record QuoteResponseRequest(bool Accept, string? Comment);

public sealed record QuoteLineDto(string Description, decimal Quantity, decimal UnitPrice, decimal LineTotal);

public sealed record QuoteDto(
    Guid Id,
    Guid EnquiryId,
    string Subject,
    string BusinessName,
    string CustomerName,
    QuoteStatus Status,
    string Currency,
    decimal Total,
    DateTime ValidUntil,
    string? Notes,
    string? ResponseComment,
    DateTime CreatedAt,
    DateTime? SentAt,
    DateTime? RespondedAt,
    IReadOnlyList<QuoteLineDto> Lines);

public sealed record AdminCreateUserRequest(string Email, string Password, string DisplayName, string? Phone, UserRole Role);
public sealed record AdminUpdateUserRequest(string Email, string DisplayName, string? Phone, UserRole Role, string? NewPassword = null);
public sealed record AdminCreateBusinessRequest(Guid OwnerId, BusinessRequest Profile, bool Verify = false);
public sealed record ReassignOwnerRequest(Guid OwnerId, string Reason);
public sealed record AdminBusinessDetailDto(BusinessDto Business, UserDto Owner, IReadOnlyList<ItemDto> Items, int Enquiries, int Quotes);
public sealed record AdminUserDetailDto(UserDto User, Guid? BusinessId, string? BusinessName, int Enquiries, int Quotes);

public sealed record PlanRequest(string Name, string? Description, decimal PriceZar, int PeriodDays, int? MaxCatalogueItems, bool Featured, bool IsActive = true);
public sealed record PlanDto(int Id, string Name, string? Description, decimal PriceZar, int PeriodDays, int? MaxCatalogueItems, bool Featured, bool IsActive)
{
    public static PlanDto From(SubscriptionPlan p) => new(p.Id, p.Name, p.Description, p.PriceZar, p.PeriodDays, p.MaxCatalogueItems, p.Featured, p.IsActive);
}

public sealed record BillingSettingsRequest(string? AccountName, string? BankName, string? AccountNumber, string? BranchCode, string? Instructions, int? FreeItemLimit);
public sealed record BillingSettingsDto(bool Configured, string? AccountName, string? BankName, string? AccountNumber, string? BranchCode, string? Instructions, int? FreeItemLimit)
{
    public static BillingSettingsDto From(BillingSettings? s) => s is null
        ? new(false, null, null, null, null, null, null)
        : new(s.IsConfigured, s.AccountName, s.BankName, s.AccountNumber, s.BranchCode, s.Instructions, s.FreeItemLimit);
}

public sealed record StartPaymentRequest(int PlanId);
public sealed record ProofRequest(string FileName, string ContentBase64);
public sealed record ReviewPaymentRequest(string? Note);
public sealed record PaymentDto(
    Guid Id,
    Guid BusinessId,
    string BusinessName,
    string Reference,
    string PlanName,
    decimal AmountZar,
    int PeriodDays,
    PaymentStatus Status,
    string? ProofFileName,
    DateTime CreatedAt,
    DateTime? SubmittedAt,
    DateTime? ReviewedAt,
    string? ReviewNote);
public sealed record SubscriptionDto(string PlanName, DateTime StartsAt, DateTime EndsAt, bool Active, int? MaxCatalogueItems, bool Featured);
public sealed record EntitlementsDto(int? MaxCatalogueItems, int CatalogueItems, bool Featured);
public sealed record BillingOverviewDto(
    BillingSettingsDto Settings,
    IReadOnlyList<PlanDto> Plans,
    EntitlementsDto Entitlements,
    IReadOnlyList<SubscriptionDto> Subscriptions,
    IReadOnlyList<PaymentDto> Payments);

public sealed record AssistantRequest(string Question);
public sealed record AssistantResponse(bool UsedAi, string Message, IReadOnlyList<BusinessDto> Businesses);

public sealed record DashboardDto(
    BusinessDto? Business,
    int ActiveItems,
    int NewEnquiries,
    int OpenEnquiries,
    int DraftQuotes,
    int AwaitingResponse,
    int AcceptedQuotes,
    decimal AcceptedValue);

public sealed record ReportRequest(string Reason);
public sealed record ResolveReportRequest(bool Dismiss, string Resolution);
public sealed record ReportDto(Guid Id, Guid BusinessId, string BusinessName, string Reason, ReportStatus Status, string? Resolution, DateTime CreatedAt);
public sealed record ModerationRequest(string? Reason);
public sealed record AdminSummaryDto(int Users, int PendingBusinesses, int VerifiedBusinesses, int SuspendedBusinesses, int Enquiries, int Quotes, int OpenReports);
public sealed record AuditDto(long Id, string ActorEmail, string Action, string TargetType, string TargetId, string? Detail, DateTime CreatedAt);
