using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Common;
using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;

namespace LocalConnect.Application.Services;

public sealed class AdminService(IAppDbContext db, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<AdminSummaryDto> SummaryAsync(CancellationToken ct) => new(
        await db.Users.CountAsync(ct),
        await db.Businesses.CountAsync(b => b.Status == BusinessStatus.Pending, ct),
        await db.Businesses.CountAsync(b => b.Status == BusinessStatus.Verified, ct),
        await db.Businesses.CountAsync(b => b.Status == BusinessStatus.Suspended, ct),
        await db.Enquiries.CountAsync(ct),
        await db.Quotes.CountAsync(ct),
        await db.Reports.CountAsync(r => r.Status == ReportStatus.Open, ct));

    public async Task<Page<EnquirySummaryDto>> EnquiriesAsync(EnquiryStatus? status, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Paging.Normalize(page, pageSize);
        var query =
            from e in db.Enquiries.AsNoTracking()
            join b in db.Businesses on e.BusinessId equals b.Id
            join u in db.Users on e.CustomerId equals u.Id
            where status == null || e.Status == status
            orderby e.UpdatedAt descending
            select new { Enquiry = e, Business = b, Customer = u };
        var total = await query.CountAsync(ct);
        var rows = await query.Skip((number - 1) * size).Take(size).ToListAsync(ct);
        var items = rows.Select(x => new EnquirySummaryDto(
            x.Enquiry.Id, x.Business.Id, x.Business.Name, x.Customer.DisplayName,
            x.Enquiry.Subject, x.Enquiry.Status, x.Enquiry.CreatedAt, x.Enquiry.UpdatedAt)).ToList();
        return new Page<EnquirySummaryDto>(items, number, size, total);
    }

    public async Task<Page<BusinessDto>> BusinessesAsync(BusinessStatus? status, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Paging.Normalize(page, pageSize);
        var query = db.Businesses.AsNoTracking().Include(b => b.Category).Where(b => status == null || b.Status == status);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(b => b.CreatedAt).Skip((number - 1) * size).Take(size).ToListAsync(ct);
        return new Page<BusinessDto>(items.ConvertAll(b => BusinessDto.From(b)), number, size, total);
    }

    public async Task<BusinessDto> ModerateAsync(Guid adminId, Guid businessId, string action, ModerationRequest request, CancellationToken ct)
    {
        var reason = Clean.Trimmed(request.Reason);
        new Validator()
            .Optional(reason, "reason", 1000)
            .Check(action is not ("reject" or "suspend") || reason is not null, "reason", "Give a reason.")
            .ThrowIfInvalid();

        var business = await db.Businesses.Include(b => b.Category).SingleOrDefaultAsync(b => b.Id == businessId, ct)
            ?? throw AppException.NotFound("Business");
        var from = business.Status;
        business.Status = (action, from) switch
        {
            ("verify", BusinessStatus.Pending or BusinessStatus.Rejected) => BusinessStatus.Verified,
            ("reject", BusinessStatus.Pending) => BusinessStatus.Rejected,
            ("suspend", BusinessStatus.Verified or BusinessStatus.Pending) => BusinessStatus.Suspended,
            ("reactivate", BusinessStatus.Suspended) => BusinessStatus.Verified,
            _ => throw AppException.Conflict($"Cannot {action} a {from.ToString().ToLowerInvariant()} business."),
        };
        business.StatusReason = action is "reject" or "suspend" ? reason : null;
        business.UpdatedAt = Now;
        Audit(adminId, $"business.{action}", "Business", business.Id, $"{from} -> {business.Status}" + (reason is null ? string.Empty : $": {reason}"));
        await db.SaveChangesAsync(ct);
        return BusinessDto.From(business);
    }

    public async Task<Page<UserDto>> UsersAsync(string? q, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Paging.Normalize(page, pageSize);
        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = Clean.Contains(q.ToLowerInvariant());
#pragma warning disable CA1304, CA1311, CA1862 // Translated to SQL lower().
            query = query.Where(u => EF.Functions.Like(u.Email, term, "\\") || EF.Functions.Like(u.DisplayName.ToLower(), term, "\\"));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await query.CountAsync(ct);
        var users = await query.OrderByDescending(u => u.CreatedAt).Skip((number - 1) * size).Take(size).ToListAsync(ct);
        return new Page<UserDto>(users.ConvertAll(UserDto.From), number, size, total);
    }

    public async Task<UserDto> SetSuspendedAsync(Guid adminId, Guid userId, bool suspended, ModerationRequest request, CancellationToken ct)
    {
        var reason = Clean.Trimmed(request.Reason);
        new Validator().Optional(reason, "reason", 1000).Check(!suspended || reason is not null, "reason", "Give a reason.").ThrowIfInvalid();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct) ?? throw AppException.NotFound("User");
        if (user.Role == UserRole.Admin)
            throw AppException.Forbidden("Administrator accounts cannot be suspended here.");

        user.IsSuspended = suspended;
        if (suspended)
        {
            var now = Now;
            await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
        }

        Audit(adminId, suspended ? "user.suspend" : "user.reactivate", "User", user.Id, reason);
        await db.SaveChangesAsync(ct);
        return UserDto.From(user);
    }

    public async Task<IReadOnlyList<ReportDto>> ReportsAsync(CancellationToken ct) =>
        await (
            from r in db.Reports
            join b in db.Businesses on r.BusinessId equals b.Id
            orderby r.Status, r.CreatedAt descending
            select new ReportDto(r.Id, b.Id, b.Name, r.Reason, r.Status, r.Resolution, r.CreatedAt)).Take(200).ToListAsync(ct);

    public async Task ResolveReportAsync(Guid adminId, Guid reportId, ResolveReportRequest request, CancellationToken ct)
    {
        new Validator().Text(request.Resolution, "resolution", 3, 1000).ThrowIfInvalid();
        var report = await db.Reports.SingleOrDefaultAsync(r => r.Id == reportId, ct) ?? throw AppException.NotFound("Report");
        if (report.Status != ReportStatus.Open)
            throw AppException.Conflict("This report has already been handled.");

        report.Status = request.Dismiss ? ReportStatus.Dismissed : ReportStatus.Resolved;
        report.Resolution = request.Resolution.Trim();
        report.ResolvedAt = Now;
        Audit(adminId, request.Dismiss ? "report.dismiss" : "report.resolve", "Report", report.Id, report.Resolution);
        await db.SaveChangesAsync(ct);
    }

    public async Task<CategoryDto> SaveCategoryAsync(Guid adminId, int? id, CategoryRequest request, CancellationToken ct)
    {
        new Validator().Text(request.Name, "name", 2, 60).ThrowIfInvalid();
        var name = request.Name.Trim();
        var slug = string.Join('-', new string(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (await db.Categories.AnyAsync(c => c.Slug == slug && c.Id != id, ct))
            throw AppException.Conflict("A category with that name already exists.");

        Category category;
        if (id is null)
        {
            category = new Category { Name = name, Slug = slug };
            db.Categories.Add(category);
        }
        else
        {
            category = await db.Categories.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound("Category");
        }

        category.Name = name;
        category.Slug = slug;
        category.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);
        Audit(adminId, id is null ? "category.create" : "category.update", "Category", category.Id, $"{name} (active: {request.IsActive})");
        await db.SaveChangesAsync(ct);
        return CategoryDto.From(category);
    }

    public async Task<IReadOnlyList<AuditDto>> AuditAsync(CancellationToken ct) =>
        await (
            from a in db.AuditEvents
            join u in db.Users on a.ActorId equals u.Id
            orderby a.Id descending
            select new AuditDto(a.Id, u.Email, a.Action, a.TargetType, a.TargetId, a.Detail, a.CreatedAt)).Take(200).ToListAsync(ct);

    private void Audit(Guid actor, string action, string type, object target, string? detail) =>
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = actor,
            Action = action,
            TargetType = type,
            TargetId = Convert.ToString(target, System.Globalization.CultureInfo.InvariantCulture)!,
            Detail = detail,
            CreatedAt = Now,
        });
}
