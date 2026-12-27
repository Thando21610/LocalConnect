using System.Net.Mail;
using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Common;
using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;

namespace LocalConnect.Application.Services;

public sealed class AdminService(IAppDbContext db, TimeProvider clock, ICredentialHasher hasher, BusinessService businesses)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<AdminSummaryDto> SummaryAsync(CancellationToken ct) => new(
        await db.Users.CountAsync(u => u.DeletedAt == null, ct),
        await db.Businesses.CountAsync(b => b.Status == BusinessStatus.Pending && b.ArchivedAt == null, ct),
        await db.Businesses.CountAsync(b => b.Status == BusinessStatus.Verified && b.ArchivedAt == null, ct),
        await db.Businesses.CountAsync(b => b.Status == BusinessStatus.Suspended && b.ArchivedAt == null, ct),
        await db.Enquiries.CountAsync(ct),
        await db.Quotes.CountAsync(ct),
        await db.Reports.CountAsync(r => r.Status == ReportStatus.Open, ct));

    public async Task<Page<EnquirySummaryDto>> EnquiriesAsync(EnquiryStatus? status, string? q, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Paging.Normalize(page, pageSize);
        var term = string.IsNullOrWhiteSpace(q) ? null : Clean.Contains(q.ToLowerInvariant());
#pragma warning disable CA1304, CA1311, CA1862 // Translated to SQL lower().
        var query =
            from e in db.Enquiries.AsNoTracking()
            join b in db.Businesses on e.BusinessId equals b.Id
            join u in db.Users on e.CustomerId equals u.Id
            where (status == null || e.Status == status)
                && (term == null || EF.Functions.Like(e.Subject.ToLower(), term, "\\")
                    || EF.Functions.Like(b.Name.ToLower(), term, "\\") || EF.Functions.Like(u.DisplayName.ToLower(), term, "\\"))
            orderby e.UpdatedAt descending, e.Id
            select new { Enquiry = e, Business = b, Customer = u };
#pragma warning restore CA1304, CA1311, CA1862
        var total = await query.CountAsync(ct);
        var rows = await query.Skip((number - 1) * size).Take(size).ToListAsync(ct);
        var items = rows.Select(x => new EnquirySummaryDto(
            x.Enquiry.Id, x.Business.Id, x.Business.Name, x.Customer.DisplayName,
            x.Enquiry.Subject, x.Enquiry.Status, x.Enquiry.CreatedAt, x.Enquiry.UpdatedAt)).ToList();
        return new Page<EnquirySummaryDto>(items, number, size, total);
    }

    // ---- Businesses ----

    public async Task<Page<BusinessDto>> BusinessesAsync(
        BusinessStatus? status, string? q, int? categoryId, bool archived, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Paging.Normalize(page, pageSize);
        var query = db.Businesses.AsNoTracking().Include(b => b.Category)
            .Where(b => (status == null || b.Status == status) && (categoryId == null || b.CategoryId == categoryId))
            .Where(b => (b.ArchivedAt != null) == archived);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = Clean.Contains(q.ToLowerInvariant());
#pragma warning disable CA1304, CA1311, CA1862 // Translated to SQL lower().
            query = query.Where(b => EF.Functions.Like(b.Name.ToLower(), term, "\\") || EF.Functions.Like(b.City.ToLower(), term, "\\"));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id).Skip((number - 1) * size).Take(size).ToListAsync(ct);
        return new Page<BusinessDto>(items.ConvertAll(b => BusinessDto.From(b)), number, size, total);
    }

    public async Task<AdminBusinessDetailDto> BusinessAsync(Guid id, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().Include(b => b.Category).SingleOrDefaultAsync(b => b.Id == id, ct)
            ?? throw AppException.NotFound("Business");
        var owner = await db.Users.AsNoTracking().SingleAsync(u => u.Id == business.OwnerId, ct);
        var items = await db.CatalogueItems.AsNoTracking()
            .Where(i => i.BusinessId == id && !i.IsArchived).OrderBy(i => i.Name).ToListAsync(ct);
        return new AdminBusinessDetailDto(
            BusinessDto.From(business),
            UserDto.From(owner),
            items.ConvertAll(ItemDto.From),
            await db.Enquiries.CountAsync(e => e.BusinessId == id, ct),
            await db.Quotes.CountAsync(x => x.BusinessId == id, ct));
    }

    public async Task<AdminBusinessDetailDto> CreateBusinessAsync(Guid adminId, AdminCreateBusinessRequest request, CancellationToken ct)
    {
        new Validator().Check(request.Profile is not null, "profile", "Enter the business details.").ThrowIfInvalid();
        await RequireOwnerCandidateAsync(request.OwnerId, ct);
        var business = await businesses.AddAsync(request.OwnerId, request.Profile!, ct);
        if (request.Verify)
            business.Status = BusinessStatus.Verified;
        Audit(adminId, "business.create", "Business", business.Id, $"{business.Name} ({business.Status})");
        await db.SaveChangesAsync(ct);
        return await BusinessAsync(business.Id, ct);
    }

    public async Task<AdminBusinessDetailDto> UpdateBusinessAsync(Guid adminId, Guid id, BusinessRequest request, CancellationToken ct)
    {
        var business = await ActiveBusinessAsync(id, ct);
        await businesses.ValidateAsync(request, business.CategoryId, ct);
        var changes = new List<string>();
        if (business.Name != request.Name.Trim())
            changes.Add($"name '{business.Name}' -> '{request.Name.Trim()}'");
        if (business.CategoryId != request.CategoryId)
            changes.Add($"category {business.CategoryId} -> {request.CategoryId}");
        businesses.Apply(business, request);
        Audit(adminId, "business.update", "Business", business.Id, changes.Count == 0 ? "Details updated" : string.Join("; ", changes));
        await db.SaveChangesAsync(ct);
        return await BusinessAsync(id, ct);
    }

    public async Task<AdminBusinessDetailDto> ReassignOwnerAsync(Guid adminId, Guid id, ReassignOwnerRequest request, CancellationToken ct)
    {
        new Validator().Text(request.Reason, "reason", 3, 500).ThrowIfInvalid();
        var business = await ActiveBusinessAsync(id, ct);
        if (business.OwnerId == request.OwnerId)
            throw AppException.Conflict("That account already owns this business.");
        await RequireOwnerCandidateAsync(request.OwnerId, ct);
        if (await db.Businesses.AnyAsync(b => b.OwnerId == request.OwnerId, ct))
            throw AppException.Conflict("That account already has a business profile.");

        Audit(adminId, "business.reassign", "Business", business.Id, $"owner {business.OwnerId} -> {request.OwnerId}: {request.Reason.Trim()}");
        business.OwnerId = request.OwnerId;
        business.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        return await BusinessAsync(id, ct);
    }

    /// <summary>Hides the listing; enquiries, quotations and payments keep their history.</summary>
    public async Task ArchiveBusinessAsync(Guid adminId, Guid id, ModerationRequest request, CancellationToken ct)
    {
        var reason = RequireReason(request);
        var business = await ActiveBusinessAsync(id, ct);
        business.ArchivedAt = Now;
        business.UpdatedAt = Now;
        Audit(adminId, "business.archive", "Business", business.Id, reason);
        await db.SaveChangesAsync(ct);
    }

    public async Task<AdminBusinessDetailDto> RestoreBusinessAsync(Guid adminId, Guid id, CancellationToken ct)
    {
        var business = await db.Businesses.SingleOrDefaultAsync(b => b.Id == id, ct) ?? throw AppException.NotFound("Business");
        if (business.ArchivedAt is null)
            throw AppException.Conflict("This business is not archived.");
        if (await db.Users.AnyAsync(u => u.Id == business.OwnerId && u.DeletedAt != null, ct))
            throw AppException.Conflict("Restore the owner's account first.");
        business.ArchivedAt = null;
        business.UpdatedAt = Now;
        Audit(adminId, "business.restore", "Business", business.Id, null);
        await db.SaveChangesAsync(ct);
        return await BusinessAsync(id, ct);
    }

    public async Task<BusinessDto> ModerateAsync(Guid adminId, Guid businessId, string action, ModerationRequest request, CancellationToken ct)
    {
        var reason = Clean.Trimmed(request.Reason);
        new Validator()
            .Optional(reason, "reason", 1000)
            .Check(action is not ("reject" or "suspend") || reason is not null, "reason", "Give a reason.")
            .ThrowIfInvalid();

        var business = await ActiveBusinessAsync(businessId, ct);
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

    // ---- Catalogue ----

    public async Task<ItemDto> SaveItemAsync(Guid adminId, Guid businessId, Guid? itemId, ItemRequest request, CancellationToken ct)
    {
        BusinessService.ValidateItem(request);
        await ActiveBusinessAsync(businessId, ct);
        var item = await businesses.WriteItemAsync(businessId, itemId, request, ct);
        Audit(adminId, itemId is null ? "item.create" : "item.update", "Item", item.Id, $"{item.Name} (business {businessId})");
        await db.SaveChangesAsync(ct);
        return ItemDto.From(item);
    }

    public async Task ArchiveItemAsync(Guid adminId, Guid businessId, Guid itemId, CancellationToken ct)
    {
        var item = await db.CatalogueItems.SingleOrDefaultAsync(i => i.Id == itemId && i.BusinessId == businessId && !i.IsArchived, ct)
            ?? throw AppException.NotFound("Item");
        item.IsArchived = true;
        item.IsActive = false;
        Audit(adminId, "item.archive", "Item", item.Id, item.Name);
        await db.SaveChangesAsync(ct);
    }

    // ---- Users ----

    public async Task<Page<UserDto>> UsersAsync(string? q, UserRole? role, string? state, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Paging.Normalize(page, pageSize);
        var query = db.Users.AsNoTracking().Where(u => role == null || u.Role == role);
        query = state switch
        {
            "active" => query.Where(u => !u.IsSuspended),
            "suspended" => query.Where(u => u.IsSuspended && u.DeletedAt == null),
            "deleted" => query.Where(u => u.DeletedAt != null),
            _ => query.Where(u => u.DeletedAt == null),
        };
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = Clean.Contains(q.ToLowerInvariant());
#pragma warning disable CA1304, CA1311, CA1862 // Translated to SQL lower().
            query = query.Where(u => EF.Functions.Like(u.Email, term, "\\") || EF.Functions.Like(u.DisplayName.ToLower(), term, "\\"));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await query.CountAsync(ct);
        var users = await query.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id).Skip((number - 1) * size).Take(size).ToListAsync(ct);
        return new Page<UserDto>(users.ConvertAll(UserDto.From), number, size, total);
    }

    public async Task<AdminUserDetailDto> UserAsync(Guid id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct) ?? throw AppException.NotFound("User");
        var business = await db.Businesses.AsNoTracking().Where(b => b.OwnerId == id).Select(b => new { b.Id, b.Name }).SingleOrDefaultAsync(ct);
        return new AdminUserDetailDto(
            UserDto.From(user),
            business?.Id,
            business?.Name,
            await db.Enquiries.CountAsync(e => e.CustomerId == id, ct),
            await db.Quotes.CountAsync(x => x.CustomerId == id, ct));
    }

    public async Task<UserDto> CreateUserAsync(Guid adminId, AdminCreateUserRequest request, CancellationToken ct)
    {
        var email = AuthService.NormalizeEmail(request.Email);
        var check = CheckUser(email, request.DisplayName, request.Phone, request.Role);
        AuthService.CheckPassword(check, request.Password, "password");
        check.ThrowIfInvalid();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            throw AppException.Conflict("An account with that email already exists.");

        var user = new User
        {
            Email = email,
            DisplayName = request.DisplayName.Trim(),
            Phone = Clean.Trimmed(request.Phone),
            Role = request.Role,
            CreatedAt = Now,
        };
        user.PasswordHash = hasher.Hash(user, request.Password);
        db.Users.Add(user);
        Audit(adminId, "user.create", "User", user.Id, user.Role.ToString());
        await db.SaveChangesAsync(ct);
        return UserDto.From(user);
    }

    public async Task<UserDto> UpdateUserAsync(Guid adminId, Guid userId, AdminUpdateUserRequest request, CancellationToken ct)
    {
        var email = AuthService.NormalizeEmail(request.Email);
        var check = CheckUser(email, request.DisplayName, request.Phone, request.Role);
        var newPassword = string.IsNullOrEmpty(request.NewPassword) ? null : request.NewPassword;
        if (newPassword is not null)
            AuthService.CheckPassword(check, newPassword, "newPassword");
        check.ThrowIfInvalid();

        await using var transaction = await db.BeginLockedAsync(LockKeys.AdminRoster, ct);
        await RequireActingAdminAsync(adminId, ct);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct) ?? throw AppException.NotFound("User");
        if (await db.Users.AnyAsync(u => u.Email == email && u.Id != userId, ct))
            throw AppException.Conflict("An account with that email already exists.");

        var roleChanged = user.Role != request.Role;
        if (roleChanged)
        {
            if (userId == adminId)
                throw AppException.Forbidden("You cannot change your own role.");
            if (user.Role == UserRole.Admin)
                await RequireAnotherAdminAsync(userId, ct);
            if (user.Role == UserRole.BusinessOwner && await db.Businesses.AnyAsync(b => b.OwnerId == userId && b.ArchivedAt == null, ct))
                throw AppException.Conflict("Reassign or archive their business before changing the role.");
        }

        if (newPassword is not null && userId == adminId)
            throw AppException.Forbidden("Change your own password from your account page.");

        var detail = roleChanged ? $"role {user.Role} -> {request.Role}" : "details";
        if (user.Email != email)
            detail += ", email";
        if (newPassword is not null)
            detail += ", password reset";
        var endSessions = roleChanged || newPassword is not null || user.Email != email;

        user.Email = email;
        user.DisplayName = request.DisplayName.Trim();
        user.Phone = Clean.Trimmed(request.Phone);
        user.Role = request.Role;
        if (newPassword is not null)
        {
            user.PasswordHash = hasher.Hash(user, newPassword);
            user.FailedSignIns = 0;
            user.LockedUntil = null;
        }

        if (endSessions && userId != adminId)
            await RevokeSessionsAsync(userId, ct);
        Audit(adminId, "user.update", "User", user.Id, detail);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return UserDto.From(user);
    }

    public async Task<UserDto> SetSuspendedAsync(Guid adminId, Guid userId, bool suspended, ModerationRequest request, CancellationToken ct)
    {
        var reason = Clean.Trimmed(request.Reason);
        new Validator().Optional(reason, "reason", 1000).Check(!suspended || reason is not null, "reason", "Give a reason.").ThrowIfInvalid();
        await using var transaction = await db.BeginLockedAsync(LockKeys.AdminRoster, ct);
        await RequireActingAdminAsync(adminId, ct);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct) ?? throw AppException.NotFound("User");
        if (suspended)
        {
            if (userId == adminId)
                throw AppException.Forbidden("You cannot suspend your own account.");
            if (user.Role == UserRole.Admin)
                await RequireAnotherAdminAsync(userId, ct);
            await RevokeSessionsAsync(userId, ct);
        }

        var restored = !suspended && user.DeletedAt is not null;
        user.IsSuspended = suspended;
        if (!suspended)
            user.DeletedAt = null;
        Audit(adminId, suspended ? "user.suspend" : restored ? "user.restore" : "user.reactivate", "User", user.Id, reason);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return UserDto.From(user);
    }

    /// <summary>Deactivates the account and archives its listing. History is kept.</summary>
    public async Task DeleteUserAsync(Guid adminId, Guid userId, ModerationRequest request, CancellationToken ct)
    {
        var reason = RequireReason(request);
        await using var transaction = await db.BeginLockedAsync(LockKeys.AdminRoster, ct);
        await RequireActingAdminAsync(adminId, ct);
        if (userId == adminId)
            throw AppException.Forbidden("You cannot delete your own account.");
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct) ?? throw AppException.NotFound("User");
        if (user.DeletedAt is not null)
            throw AppException.Conflict("This account is already deleted.");
        if (user.Role == UserRole.Admin)
            await RequireAnotherAdminAsync(userId, ct);

        user.DeletedAt = Now;
        user.IsSuspended = true;
        await RevokeSessionsAsync(userId, ct);
        var business = await db.Businesses.SingleOrDefaultAsync(b => b.OwnerId == userId && b.ArchivedAt == null, ct);
        if (business is not null)
        {
            business.ArchivedAt = Now;
            business.UpdatedAt = Now;
            Audit(adminId, "business.archive", "Business", business.Id, "Owner account deleted");
        }

        Audit(adminId, "user.delete", "User", user.Id, reason);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // ---- Reports, categories, audit ----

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

    public async Task DeleteCategoryAsync(Guid adminId, int id, CancellationToken ct)
    {
        var category = await db.Categories.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound("Category");
        if (await db.Businesses.AnyAsync(b => b.CategoryId == id, ct))
            throw AppException.Conflict("Businesses use this category. Deactivate it or move them first.");
        db.Categories.Remove(category);
        Audit(adminId, "category.delete", "Category", id, category.Name);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AuditDto>> AuditAsync(int? page, CancellationToken ct)
    {
        var (number, _) = Paging.Normalize(page, null);
        return await (
            from a in db.AuditEvents
            join u in db.Users on a.ActorId equals u.Id
            orderby a.Id descending
            select new AuditDto(a.Id, u.Email, a.Action, a.TargetType, a.TargetId, a.Detail, a.CreatedAt))
            .Skip((number - 1) * 200).Take(200).ToListAsync(ct);
    }

    private static Validator CheckUser(string email, string? displayName, string? phone, UserRole role) =>
        new Validator()
            .Check(email.Length <= 254 && MailAddress.TryCreate(email, out var parsed) && parsed.Address == email, "email", "Enter a valid email address.")
            .Text(displayName, "displayName", 2, 80)
            .Optional(phone, "phone", 30)
            .Check(Enum.IsDefined(role), "role", "Choose a role.");

    private static string RequireReason(ModerationRequest request)
    {
        var reason = Clean.Trimmed(request.Reason);
        new Validator().Optional(reason, "reason", 1000).Check(reason is not null, "reason", "Give a reason.").ThrowIfInvalid();
        return reason!;
    }

    /// <summary>Re-checked under the roster lock: another administrator may have just removed this one.</summary>
    private async Task RequireActingAdminAsync(Guid adminId, CancellationToken ct)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == adminId && u.Role == UserRole.Admin && !u.IsSuspended, ct))
            throw AppException.Forbidden("Your administrator access has been removed.");
    }

    private async Task RequireAnotherAdminAsync(Guid userId, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id != userId && u.Role == UserRole.Admin && !u.IsSuspended, ct))
            throw AppException.Conflict("This is the last active administrator.");
    }

    private async Task RequireOwnerCandidateAsync(Guid ownerId, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == ownerId && u.Role == UserRole.BusinessOwner && !u.IsSuspended, ct))
            throw AppException.BadRequest("Choose an active business owner account.");
    }

    private async Task<Business> ActiveBusinessAsync(Guid id, CancellationToken ct)
    {
        var business = await db.Businesses.Include(b => b.Category).SingleOrDefaultAsync(b => b.Id == id, ct)
            ?? throw AppException.NotFound("Business");
        return business.ArchivedAt is null ? business : throw AppException.Conflict("Restore this business first.");
    }

    private async Task RevokeSessionsAsync(Guid userId, CancellationToken ct)
    {
        var now = Now;
        await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }

    private void Audit(Guid actor, string action, string type, object target, string? detail) =>
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = actor,
            Action = action,
            TargetType = type,
            TargetId = Convert.ToString(target, System.Globalization.CultureInfo.InvariantCulture)!,
            Detail = detail is { Length: > 1100 } ? detail[..1100] : detail,
            CreatedAt = Now,
        });
}
