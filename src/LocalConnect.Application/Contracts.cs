using LocalConnect.Domain;

namespace LocalConnect.Application;

public sealed record RegisterRequest(string Email, string Password, string DisplayName, string? Phone, string Role);
public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record UpdateProfileRequest(string DisplayName, string? Phone);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record UserDto(Guid Id, string Email, string DisplayName, string? Phone, UserRole Role, bool IsSuspended, DateTime CreatedAt)
{
    public static UserDto From(User u) => new(u.Id, u.Email, u.DisplayName, u.Phone, u.Role, u.IsSuspended, u.CreatedAt);
}

public sealed record AuthResponse(string AccessToken, DateTime AccessTokenExpiresAt, string RefreshToken, UserDto User);

public sealed record CategoryDto(int Id, string Name, string Slug, bool IsActive)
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
    string? OpeningHours);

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
    DateTime UpdatedAt)
{
    public static BusinessDto From(Business b, bool includeReason = true) => new(
        b.Id, b.CategoryId, b.Category?.Name ?? string.Empty, b.Name, b.Description, b.City, b.Address, b.Phone,
        b.Email, b.Website, b.OpeningHours, b.Status, includeReason ? b.StatusReason : null, b.CreatedAt, b.UpdatedAt);
}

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
