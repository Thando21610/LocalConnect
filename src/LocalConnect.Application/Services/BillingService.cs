using System.Security.Cryptography;
using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Common;
using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;

namespace LocalConnect.Application.Services;

/// <summary>
/// Manual EFT subscriptions. Nothing is marked paid automatically: a business uploads proof and an
/// administrator, having checked the bank account, approves or rejects it.
/// </summary>
public sealed class BillingService(IAppDbContext db, TimeProvider clock)
{
    public const int MaxProofBytes = 5 * 1024 * 1024;

    // No 0/O or 1/I so a reference can be typed into a banking app.
    private const string ReferenceAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<BillingOverviewDto> OverviewAsync(Guid ownerId, CancellationToken ct)
    {
        var business = await OwnedAsync(ownerId, ct);
        var now = Now;
        var subscriptions = await db.Subscriptions.AsNoTracking()
            .Where(s => s.BusinessId == business.Id)
            .OrderByDescending(s => s.EndsAt)
            .Take(50)
            .ToListAsync(ct);
        var plans = await db.Plans.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.PriceZar).ToListAsync(ct);
        return new BillingOverviewDto(
            await SettingsAsync(ct),
            plans.ConvertAll(PlanDto.From),
            await EntitlementsAsync(business.Id, ct),
            subscriptions.ConvertAll(s => new SubscriptionDto(s.PlanName, s.StartsAt, s.EndsAt, s.StartsAt <= now && s.EndsAt > now, s.MaxCatalogueItems, s.Featured)),
            await PaymentsAsync(db.Payments.Where(p => p.BusinessId == business.Id), ct));
    }

    /// <summary>What the business may use right now. Only approved, unexpired subscriptions count.</summary>
    public async Task<EntitlementsDto> EntitlementsAsync(Guid businessId, CancellationToken ct)
    {
        var now = Now;
        var active = await db.Subscriptions.AsNoTracking()
            .Where(s => s.BusinessId == businessId && s.StartsAt <= now && s.EndsAt > now)
            .ToListAsync(ct);
        var free = await db.BillingSettings.AsNoTracking().Select(s => s.FreeItemLimit).FirstOrDefaultAsync(ct);
        int? max = free;
        if (free is not null && active.Count > 0)
            max = active.Any(s => s.MaxCatalogueItems is null) ? null : Math.Max(free.Value, active.Max(s => s.MaxCatalogueItems!.Value));
        var used = await db.CatalogueItems.CountAsync(i => i.BusinessId == businessId && !i.IsArchived, ct);
        return new EntitlementsDto(max, used, active.Any(s => s.Featured));
    }

    /// <summary>Issues a unique EFT reference for a plan. An unpaid request is replaced.</summary>
    public async Task<PaymentDto> StartAsync(Guid ownerId, StartPaymentRequest request, CancellationToken ct)
    {
        await using var transaction = await db.BeginLockedAsync(LockKeys.Billing, ct);
        var business = await OwnedAsync(ownerId, ct);
        if (business.ArchivedAt is not null || business.Status == BusinessStatus.Suspended)
            throw AppException.Forbidden("This listing cannot subscribe at the moment.");
        if (!(await SettingsAsync(ct)).Configured)
            throw AppException.Conflict("EFT payments are not set up yet. Please contact the administrator.");
        var plan = await db.Plans.SingleOrDefaultAsync(p => p.Id == request.PlanId && p.IsActive, ct)
            ?? throw AppException.NotFound("Plan");

        var open = await db.Payments
            .Where(p => p.BusinessId == business.Id && (p.Status == PaymentStatus.AwaitingProof || p.Status == PaymentStatus.PendingReview))
            .ToListAsync(ct);
        if (open.Any(p => p.Status == PaymentStatus.PendingReview))
            throw AppException.Conflict("A payment is already waiting for review.");
        foreach (var stale in open)
            stale.Status = PaymentStatus.Cancelled;

        var payment = new Payment
        {
            BusinessId = business.Id,
            PlanId = plan.Id,
            Reference = "LC-" + RandomNumberGenerator.GetString(ReferenceAlphabet, 8),
            PlanName = plan.Name,
            AmountZar = plan.PriceZar,
            PeriodDays = plan.PeriodDays,
            MaxCatalogueItems = plan.MaxCatalogueItems,
            Featured = plan.Featured,
            CreatedAt = Now,
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await PaymentAsync(payment.Id, ct);
    }

    public async Task<PaymentDto> UploadProofAsync(Guid ownerId, Guid paymentId, ProofRequest request, CancellationToken ct)
    {
        await using var transaction = await db.BeginLockedAsync(LockKeys.Billing, ct);
        var business = await OwnedAsync(ownerId, ct);
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == paymentId && p.BusinessId == business.Id, ct)
            ?? throw AppException.NotFound("Payment");
        if (payment.Status != PaymentStatus.AwaitingProof)
            throw AppException.Conflict("Proof can no longer be uploaded for this payment.");

        var content = Decode(request.ContentBase64);
        // The type comes from the file's own signature, never from the client.
        var type = content is null ? null : Sniff(content);
        var name = Path.GetFileName((request.FileName ?? string.Empty).Replace('\\', '/')).Trim();
        new Validator()
            .Check(type is not null, "file", "Upload a PDF, PNG or JPEG of up to 5 MB.")
            .Check(name.Length is > 0 and <= 120 && !name.Any(char.IsControl), "fileName", "Use a shorter file name.")
            .ThrowIfInvalid();

        db.PaymentProofs.Add(new PaymentProof { PaymentId = payment.Id, Content = content! });
        payment.ProofFileName = name;
        payment.ProofContentType = type;
        payment.Status = PaymentStatus.PendingReview;
        payment.SubmittedAt = Now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await PaymentAsync(payment.Id, ct);
    }

    public async Task<(byte[] Content, string ContentType, string FileName)> ProofAsync(Guid userId, bool isAdmin, Guid paymentId, CancellationToken ct)
    {
        var row = await (
            from p in db.Payments
            join f in db.PaymentProofs on p.Id equals f.PaymentId
            join b in db.Businesses on p.BusinessId equals b.Id
            where p.Id == paymentId && (isAdmin || b.OwnerId == userId)
            select new { f.Content, p.ProofContentType, p.ProofFileName }).SingleOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Proof of payment");
        return (row.Content, row.ProofContentType!, row.ProofFileName!);
    }

    public async Task<Page<PaymentDto>> AdminPaymentsAsync(PaymentStatus? status, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Paging.Normalize(page, pageSize);
        var query = db.Payments.Where(p => status == null || p.Status == status);
        var total = await query.CountAsync(ct);
        var ids = await query.OrderByDescending(p => p.CreatedAt).Skip((number - 1) * size).Take(size).Select(p => p.Id).ToListAsync(ct);
        return new Page<PaymentDto>(await PaymentsAsync(db.Payments.Where(p => ids.Contains(p.Id)), ct), number, size, total);
    }

    public async Task<PaymentDto> ReviewAsync(Guid adminId, Guid paymentId, bool approve, ReviewPaymentRequest request, CancellationToken ct)
    {
        var note = Clean.Trimmed(request.Note);
        new Validator().Optional(note, "note", 1000).Check(approve || note is not null, "note", "Say why the payment is rejected.").ThrowIfInvalid();

        await using var transaction = await db.BeginLockedAsync(LockKeys.Billing, ct);
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == paymentId, ct) ?? throw AppException.NotFound("Payment");
        if (payment.Status != PaymentStatus.PendingReview)
            throw AppException.Conflict("Only a payment waiting for review can be approved or rejected.");

        var now = Now;
        payment.Status = approve ? PaymentStatus.Approved : PaymentStatus.Rejected;
        payment.ReviewedAt = now;
        payment.ReviewedBy = adminId;
        payment.ReviewNote = note;
        if (approve)
        {
            // Renewing the same plan early continues from the current end date.
            var currentEnd = await db.Subscriptions
                .Where(s => s.BusinessId == payment.BusinessId && s.PlanId == payment.PlanId && s.EndsAt > now)
                .MaxAsync(s => (DateTime?)s.EndsAt, ct);
            var start = currentEnd ?? now;
            db.Subscriptions.Add(new Subscription
            {
                BusinessId = payment.BusinessId,
                PlanId = payment.PlanId,
                PaymentId = payment.Id,
                PlanName = payment.PlanName,
                MaxCatalogueItems = payment.MaxCatalogueItems,
                Featured = payment.Featured,
                StartsAt = start,
                EndsAt = start.AddDays(payment.PeriodDays),
            });
        }

        Audit(adminId, approve ? "payment.approve" : "payment.reject", "Payment", payment.Id,
            $"{payment.Reference} R{payment.AmountZar:0.00} {payment.PlanName}" + (note is null ? string.Empty : $": {note}"));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await PaymentAsync(payment.Id, ct);
    }

    public async Task<BillingSettingsDto> SettingsAsync(CancellationToken ct) =>
        BillingSettingsDto.From(await db.BillingSettings.AsNoTracking().SingleOrDefaultAsync(ct));

    public async Task<BillingSettingsDto> SaveSettingsAsync(Guid adminId, BillingSettingsRequest r, CancellationToken ct)
    {
        new Validator()
            .Optional(r.AccountName, "accountName", 100)
            .Optional(r.BankName, "bankName", 60)
            .Optional(r.AccountNumber, "accountNumber", 34)
            .Optional(r.BranchCode, "branchCode", 20)
            .Optional(r.Instructions, "instructions", 500)
            .Check(r.FreeItemLimit is null or >= 0 and <= 10_000, "freeItemLimit", "Leave blank for unlimited, or enter a number up to 10000.")
            .ThrowIfInvalid();

        var settings = await db.BillingSettings.SingleOrDefaultAsync(ct);
        if (settings is null)
        {
            settings = new BillingSettings();
            db.BillingSettings.Add(settings);
        }

        settings.AccountName = Clean.Trimmed(r.AccountName);
        settings.BankName = Clean.Trimmed(r.BankName);
        settings.AccountNumber = Clean.Trimmed(r.AccountNumber);
        settings.BranchCode = Clean.Trimmed(r.BranchCode);
        settings.Instructions = Clean.Trimmed(r.Instructions);
        settings.FreeItemLimit = r.FreeItemLimit;
        settings.UpdatedAt = Now;
        // Account numbers stay out of the audit trail.
        Audit(adminId, "billing.settings", "BillingSettings", BillingSettings.SingletonId, $"Updated; configured: {settings.IsConfigured}");
        await db.SaveChangesAsync(ct);
        return BillingSettingsDto.From(settings);
    }

    public async Task<IReadOnlyList<PlanDto>> PlansAsync(CancellationToken ct) =>
        (await db.Plans.AsNoTracking().OrderBy(p => p.PriceZar).ToListAsync(ct)).ConvertAll(PlanDto.From);

    public async Task<PlanDto> SavePlanAsync(Guid adminId, int? id, PlanRequest r, CancellationToken ct)
    {
        new Validator()
            .Text(r.Name, "name", 2, 60)
            .Optional(r.Description, "description", 500)
            .Check(r.PriceZar is > 0 and <= 1_000_000, "priceZar", "Enter a price above zero.")
            .Check(r.PeriodDays is >= 1 and <= 1100, "periodDays", "Enter the number of days the plan lasts.")
            .Check(r.MaxCatalogueItems is null or >= 0 and <= 10_000, "maxCatalogueItems", "Leave blank for unlimited.")
            .ThrowIfInvalid();
        var name = r.Name.Trim();
        if (await db.Plans.AnyAsync(p => p.Name == name && p.Id != id, ct))
            throw AppException.Conflict("A plan with that name already exists.");

        SubscriptionPlan plan;
        if (id is null)
        {
            plan = new SubscriptionPlan { Name = name };
            db.Plans.Add(plan);
        }
        else
        {
            plan = await db.Plans.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw AppException.NotFound("Plan");
        }

        plan.Name = name;
        plan.Description = Clean.Trimmed(r.Description);
        plan.PriceZar = Math.Round(r.PriceZar, 2);
        plan.PeriodDays = r.PeriodDays;
        plan.MaxCatalogueItems = r.MaxCatalogueItems;
        plan.Featured = r.Featured;
        plan.IsActive = r.IsActive;
        await using var transaction = await db.BeginLockedAsync(LockKeys.Billing, ct);
        await db.SaveChangesAsync(ct);
        Audit(adminId, id is null ? "plan.create" : "plan.update", "Plan", plan.Id, $"{name} R{plan.PriceZar:0.00} / {plan.PeriodDays} days (active: {plan.IsActive})");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return PlanDto.From(plan);
    }

    private async Task<PaymentDto> PaymentAsync(Guid id, CancellationToken ct) =>
        (await PaymentsAsync(db.Payments.Where(p => p.Id == id), ct))[0];

    private async Task<IReadOnlyList<PaymentDto>> PaymentsAsync(IQueryable<Payment> query, CancellationToken ct)
    {
        var rows = await (
            from p in query.AsNoTracking()
            join b in db.Businesses on p.BusinessId equals b.Id
            orderby p.CreatedAt descending
            select new { Payment = p, b.Name }).Take(100).ToListAsync(ct);
        return rows.ConvertAll(x => new PaymentDto(
            x.Payment.Id, x.Payment.BusinessId, x.Name, x.Payment.Reference, x.Payment.PlanName, x.Payment.AmountZar, x.Payment.PeriodDays,
            x.Payment.Status, x.Payment.ProofFileName, x.Payment.CreatedAt, x.Payment.SubmittedAt, x.Payment.ReviewedAt, x.Payment.ReviewNote));
    }

    private async Task<Business> OwnedAsync(Guid ownerId, CancellationToken ct) =>
        await db.Businesses.AsNoTracking().SingleOrDefaultAsync(b => b.OwnerId == ownerId, ct)
        ?? throw AppException.NotFound("Business profile");

    private static byte[]? Decode(string? base64)
    {
        if (string.IsNullOrEmpty(base64) || base64.Length > (MaxProofBytes + 2) / 3 * 4)
            return null;
        var buffer = new byte[base64.Length / 4 * 3 + 3];
        return Convert.TryFromBase64String(base64, buffer, out var written) && written <= MaxProofBytes ? buffer[..written] : null;
    }

    private static string? Sniff(ReadOnlySpan<byte> content) =>
        content.StartsWith("%PDF-"u8) ? "application/pdf"
        : content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "image/png"
        : content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : null;

    private void Audit(Guid actor, string action, string type, object target, string detail) =>
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = actor,
            Action = action,
            TargetType = type,
            TargetId = Convert.ToString(target, System.Globalization.CultureInfo.InvariantCulture)!,
            Detail = detail.Length > 1100 ? detail[..1100] : detail,
            CreatedAt = Now,
        });
}
