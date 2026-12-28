using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Common;
using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;

namespace LocalConnect.Application.Services;

/// <summary>
/// Enquiries and quotations. Access is limited to the enquiring customer and the owner of the
/// business enquired about; anyone else gets "not found".
/// </summary>
public sealed class EnquiryService(IAppDbContext db, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<EnquiryDetailDto> CreateAsync(Guid customerId, CreateEnquiryRequest request, CancellationToken ct)
    {
        new Validator().Text(request.Subject, "subject", 3, 150).Text(request.Message, "message", 5, 4000).ThrowIfInvalid();

        var business = await db.Businesses.Listed().SingleOrDefaultAsync(b => b.Id == request.BusinessId, ct)
            ?? throw AppException.NotFound("Business");
        if (request.ItemId is { } itemId
            && !await db.CatalogueItems.AnyAsync(i => i.Id == itemId && i.BusinessId == business.Id && i.IsActive && !i.IsArchived, ct))
            throw AppException.NotFound("Item");

        var enquiry = new Enquiry
        {
            BusinessId = business.Id,
            CustomerId = customerId,
            ItemId = request.ItemId,
            Subject = request.Subject.Trim(),
            Status = EnquiryStatus.New,
            CreatedAt = Now,
            UpdatedAt = Now,
        };
        enquiry.Messages.Add(new EnquiryMessage { SenderId = customerId, Body = request.Message.Trim(), CreatedAt = Now });
        db.Enquiries.Add(enquiry);
        await db.SaveChangesAsync(ct);
        return await DetailAsync(customerId, enquiry.Id, ct);
    }

    public Task<IReadOnlyList<EnquirySummaryDto>> ForCustomerAsync(Guid customerId, CancellationToken ct) =>
        SummariesAsync(db.Enquiries.Where(e => e.CustomerId == customerId), ct);

    public Task<IReadOnlyList<EnquirySummaryDto>> ForBusinessAsync(Guid ownerId, EnquiryStatus? status, CancellationToken ct) =>
        SummariesAsync(db.Enquiries.Where(e => e.Business!.OwnerId == ownerId && (status == null || e.Status == status)), ct);

    public async Task<EnquiryDetailDto> AdminDetailAsync(Guid enquiryId, CancellationToken ct)
    {
        var enquiry = await db.Enquiries.Include(e => e.Business).Include(e => e.Customer)
            .SingleOrDefaultAsync(e => e.Id == enquiryId, ct) ?? throw AppException.NotFound("Enquiry");
        var messages = await (
            from m in db.EnquiryMessages
            join u in db.Users on m.SenderId equals u.Id
            where m.EnquiryId == enquiryId
            orderby m.CreatedAt
            select new MessageDto(m.Id, m.SenderId, u.DisplayName, m.Body, m.CreatedAt)).ToListAsync(ct);
        var itemName = enquiry.ItemId is null ? null
            : await db.CatalogueItems.Where(i => i.Id == enquiry.ItemId).Select(i => i.Name).SingleOrDefaultAsync(ct);
        var quotes = await QuotesAsync(db.Quotes.Where(q => q.EnquiryId == enquiryId), ct);
        return new EnquiryDetailDto(Summary(enquiry), itemName, messages, quotes);
    }

    public async Task<EnquiryDetailDto> AdminReplyAsync(Guid adminId, Guid enquiryId, MessageRequest request, CancellationToken ct)
    {
        new Validator().Text(request.Body, "body", 1, 4000).ThrowIfInvalid();
        var enquiry = await db.Enquiries.SingleOrDefaultAsync(e => e.Id == enquiryId, ct)
            ?? throw AppException.NotFound("Enquiry");
        db.EnquiryMessages.Add(new EnquiryMessage
        {
            EnquiryId = enquiry.Id,
            SenderId = adminId,
            Body = request.Body.Trim(),
            CreatedAt = Now,
        });
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = adminId,
            Action = "enquiry.admin_reply",
            TargetType = "Enquiry",
            TargetId = enquiry.Id.ToString(),
            Detail = "Administrator replied to the enquiry conversation.",
            CreatedAt = Now,
        });
        enquiry.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        return await AdminDetailAsync(enquiryId, ct);
    }

    public async Task<EnquiryDetailDto> AdminSetStatusAsync(Guid adminId, Guid enquiryId, EnquiryStatus status, CancellationToken ct)
    {
        new Validator().Check(Enum.IsDefined(status), "status", "Unknown status.").ThrowIfInvalid();
        var enquiry = await db.Enquiries.SingleOrDefaultAsync(e => e.Id == enquiryId, ct)
            ?? throw AppException.NotFound("Enquiry");
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = adminId,
            Action = "enquiry.status",
            TargetType = "Enquiry",
            TargetId = enquiry.Id.ToString(),
            Detail = $"{enquiry.Status} -> {status}",
            CreatedAt = Now,
        });
        enquiry.Status = status;
        enquiry.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        return await AdminDetailAsync(enquiryId, ct);
    }

    public async Task<EnquiryDetailDto> DetailAsync(Guid userId, Guid enquiryId, CancellationToken ct)
    {
        var enquiry = await ParticipantAsync(userId, enquiryId, ct);
        var messages = await (
            from m in db.EnquiryMessages
            join u in db.Users on m.SenderId equals u.Id
            where m.EnquiryId == enquiryId
            orderby m.CreatedAt
            select new MessageDto(m.Id, m.SenderId, u.DisplayName, m.Body, m.CreatedAt)).ToListAsync(ct);
        var itemName = enquiry.ItemId is null
            ? null
            : await db.CatalogueItems.Where(i => i.Id == enquiry.ItemId).Select(i => i.Name).SingleOrDefaultAsync(ct);
        var isOwner = enquiry.Business!.OwnerId == userId;
        // Drafts are private to the business.
        var quotes = await QuotesAsync(db.Quotes.Where(q => q.EnquiryId == enquiryId && (isOwner || q.Status != QuoteStatus.Draft)), ct);
        return new EnquiryDetailDto(Summary(enquiry), itemName, messages, quotes);
    }

    public async Task<EnquiryDetailDto> ReplyAsync(Guid userId, Guid enquiryId, MessageRequest request, CancellationToken ct)
    {
        new Validator().Text(request.Body, "body", 1, 4000).ThrowIfInvalid();
        var enquiry = await ParticipantAsync(userId, enquiryId, ct);
        if (enquiry.Status == EnquiryStatus.Closed)
            throw AppException.Conflict("This enquiry is closed.");

        db.EnquiryMessages.Add(new EnquiryMessage { EnquiryId = enquiry.Id, SenderId = userId, Body = request.Body.Trim(), CreatedAt = Now });
        if (enquiry.Status == EnquiryStatus.New && enquiry.Business!.OwnerId == userId)
            enquiry.Status = EnquiryStatus.InProgress;
        enquiry.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        return await DetailAsync(userId, enquiryId, ct);
    }

    public async Task<EnquiryDetailDto> SetStatusAsync(Guid userId, Guid enquiryId, EnquiryStatus status, CancellationToken ct)
    {
        new Validator().Check(Enum.IsDefined(status), "status", "Unknown status.").ThrowIfInvalid();
        var enquiry = await ParticipantAsync(userId, enquiryId, ct);
        if (enquiry.Business!.OwnerId != userId && status != EnquiryStatus.Closed)
            throw AppException.Forbidden("Customers can only close an enquiry.");

        enquiry.Status = status;
        enquiry.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        return await DetailAsync(userId, enquiryId, ct);
    }

    public async Task<QuoteDto> CreateQuoteAsync(Guid ownerId, QuoteRequest request, CancellationToken ct)
    {
        ValidateQuote(request);
        var enquiry = await db.Enquiries.SingleOrDefaultAsync(e => e.Id == request.EnquiryId && e.Business!.OwnerId == ownerId, ct)
            ?? throw AppException.NotFound("Enquiry");
        await EnsureCanSendAsync(ownerId, enquiry, ct);

        var quote = new Quote
        {
            EnquiryId = enquiry.Id,
            BusinessId = enquiry.BusinessId,
            CustomerId = enquiry.CustomerId,
            CreatedAt = Now,
        };
        Apply(quote, request, enquiry);
        db.Quotes.Add(quote);
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(ownerId, quote.Id, ct);
    }

    public async Task<QuoteDto> UpdateDraftAsync(Guid ownerId, Guid quoteId, QuoteRequest request, CancellationToken ct)
    {
        ValidateQuote(request);
        var quote = await OwnedQuoteAsync(ownerId, quoteId, ct);
        if (quote.Status != QuoteStatus.Draft)
            throw AppException.Conflict("Only draft quotations can be edited.");
        var enquiry = await db.Enquiries.SingleAsync(e => e.Id == quote.EnquiryId, ct);
        await EnsureCanSendAsync(ownerId, enquiry, ct);

        db.QuoteLines.RemoveRange(quote.Lines);
        Apply(quote, request, enquiry);
        db.QuoteLines.AddRange(quote.Lines);
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(ownerId, quote.Id, ct);
    }

    public async Task<QuoteDto> SendAsync(Guid ownerId, Guid quoteId, CancellationToken ct)
    {
        var quote = await OwnedQuoteAsync(ownerId, quoteId, ct);
        if (quote.Status != QuoteStatus.Draft)
            throw AppException.Conflict("This quotation has already been sent.");
        if (quote.ValidUntil < Now)
            throw AppException.BadRequest("Update the validity date before sending.");
        var enquiry = await db.Enquiries.SingleAsync(e => e.Id == quote.EnquiryId, ct);
        await EnsureCanSendAsync(ownerId, enquiry, ct);

        MarkSent(quote, enquiry);
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(ownerId, quoteId, ct);
    }

    public Task<IReadOnlyList<QuoteDto>> QuotesForBusinessAsync(Guid ownerId, CancellationToken ct) =>
        QuotesAsync(db.Quotes.Where(q => q.Enquiry!.Business!.OwnerId == ownerId), ct);

    public Task<IReadOnlyList<QuoteDto>> QuotesForCustomerAsync(Guid customerId, CancellationToken ct) =>
        QuotesAsync(db.Quotes.Where(q => q.CustomerId == customerId && q.Status != QuoteStatus.Draft), ct);

    public async Task<QuoteDto> QuoteAsync(Guid userId, Guid quoteId, CancellationToken ct)
    {
        var quotes = await QuotesAsync(
            db.Quotes.Where(q => q.Id == quoteId
                && (q.Enquiry!.Business!.OwnerId == userId || (q.CustomerId == userId && q.Status != QuoteStatus.Draft))),
            ct);
        return quotes.Count == 1 ? quotes[0] : throw AppException.NotFound("Quotation");
    }

    public async Task<QuoteDto> RespondAsync(Guid customerId, Guid quoteId, QuoteResponseRequest request, CancellationToken ct)
    {
        new Validator().Optional(request.Comment, "comment", 1000).ThrowIfInvalid();
        var quote = await db.Quotes.AsNoTracking().SingleOrDefaultAsync(q => q.Id == quoteId && q.CustomerId == customerId && q.Status != QuoteStatus.Draft, ct)
            ?? throw AppException.NotFound("Quotation");
        var effective = quote.EffectiveStatus(Now);
        if (effective != QuoteStatus.Sent)
            throw AppException.Conflict(effective == QuoteStatus.Expired ? "This quotation has expired." : "This quotation has already been answered.");

        var now = Now;
        var status = request.Accept ? QuoteStatus.Accepted : QuoteStatus.Declined;
        var comment = Clean.Trimmed(request.Comment);
        // Conditional update: only the first answer wins.
        var updated = await db.Quotes
            .Where(q => q.Id == quoteId && q.Status == QuoteStatus.Sent)
            .ExecuteUpdateAsync(
                s => s.SetProperty(q => q.Status, status)
                    .SetProperty(q => q.RespondedAt, now)
                    .SetProperty(q => q.ResponseComment, comment),
                ct);
        if (updated != 1)
            throw AppException.Conflict("This quotation has already been answered.");

        var enquiry = await db.Enquiries.SingleAsync(e => e.Id == quote.EnquiryId, ct);
        enquiry.UpdatedAt = now;
        db.EnquiryMessages.Add(new EnquiryMessage
        {
            EnquiryId = enquiry.Id,
            SenderId = customerId,
            Body = (request.Accept ? "Accepted the quotation." : "Declined the quotation.") + (comment is null ? string.Empty : $" {comment}"),
            CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(customerId, quoteId, ct);
    }

    private async Task EnsureCanSendAsync(Guid ownerId, Enquiry enquiry, CancellationToken ct)
    {
        if (enquiry.Status == EnquiryStatus.Closed)
            throw AppException.Conflict("This enquiry is closed.");
        if (await db.Businesses.AnyAsync(b => b.OwnerId == ownerId && (b.Status == BusinessStatus.Suspended || b.ArchivedAt != null), ct))
            throw AppException.Forbidden("Your business is suspended.");
    }

    private void ValidateQuote(QuoteRequest request)
    {
        var lines = request.Lines ?? [];
        new Validator()
            .Check(lines.Count is >= 1 and <= 50, "lines", "Add between 1 and 50 line items.")
            .Check(
                lines.All(l => l is not null
                    && !string.IsNullOrWhiteSpace(l.Description) && l.Description.Length <= 200
                    && l.Quantity is > 0 and <= 100_000
                    && l.UnitPrice is >= 0 and <= 10_000_000),
                "lines",
                "Each line needs a description, a quantity above zero and a price of zero or more.")
            .Check(request.ValidUntil.ToUniversalTime() > Now && request.ValidUntil.ToUniversalTime() < Now.AddYears(1), "validUntil", "Choose a date within the next year.")
            .Optional(request.Notes, "notes", 2000)
            .ThrowIfInvalid();
    }

    private void Apply(Quote quote, QuoteRequest request, Enquiry enquiry)
    {
        quote.ValidUntil = request.ValidUntil.ToUniversalTime();
        quote.Notes = Clean.Trimmed(request.Notes);
        quote.ReplaceLines(request.Lines.Select(l => new QuoteLine
        {
            Description = l.Description.Trim(),
            Quantity = Math.Round(l.Quantity, 2),
            UnitPrice = Math.Round(l.UnitPrice, 2),
        }).ToList());
        if (request.Send)
            MarkSent(quote, enquiry);
    }

    private void MarkSent(Quote quote, Enquiry enquiry)
    {
        quote.Status = QuoteStatus.Sent;
        quote.SentAt = Now;
        enquiry.Status = EnquiryStatus.Quoted;
        enquiry.UpdatedAt = Now;
    }

    private async Task<Quote> OwnedQuoteAsync(Guid ownerId, Guid quoteId, CancellationToken ct) =>
        await db.Quotes.Include(q => q.Lines).SingleOrDefaultAsync(q => q.Id == quoteId && q.Enquiry!.Business!.OwnerId == ownerId, ct)
        ?? throw AppException.NotFound("Quotation");

    private async Task<Enquiry> ParticipantAsync(Guid userId, Guid enquiryId, CancellationToken ct) =>
        await db.Enquiries.Include(e => e.Business).Include(e => e.Customer)
            .SingleOrDefaultAsync(e => e.Id == enquiryId && (e.CustomerId == userId || e.Business!.OwnerId == userId), ct)
        ?? throw AppException.NotFound("Enquiry");

    private static EnquirySummaryDto Summary(Enquiry e) =>
        new(e.Id, e.BusinessId, e.Business!.Name, e.Customer!.DisplayName, e.Subject, e.Status, e.CreatedAt, e.UpdatedAt);

    private static async Task<IReadOnlyList<EnquirySummaryDto>> SummariesAsync(IQueryable<Enquiry> query, CancellationToken ct) =>
        await query.AsNoTracking()
            .OrderByDescending(e => e.UpdatedAt)
            .Take(200)
            .Select(e => new EnquirySummaryDto(e.Id, e.BusinessId, e.Business!.Name, e.Customer!.DisplayName, e.Subject, e.Status, e.CreatedAt, e.UpdatedAt))
            .ToListAsync(ct);

    private async Task<IReadOnlyList<QuoteDto>> QuotesAsync(IQueryable<Quote> query, CancellationToken ct)
    {
        var quotes = await query.AsNoTracking()
            .Include(q => q.Lines)
            .Include(q => q.Enquiry!).ThenInclude(e => e.Business)
            .Include(q => q.Enquiry!).ThenInclude(e => e.Customer)
            .OrderByDescending(q => q.CreatedAt)
            .Take(200)
            .ToListAsync(ct);
        var now = Now;
        return quotes.ConvertAll(q => new QuoteDto(
            q.Id, q.EnquiryId, q.Enquiry!.Subject, q.Enquiry.Business!.Name, q.Enquiry.Customer!.DisplayName,
            q.EffectiveStatus(now), q.Currency, q.Total, q.ValidUntil, q.Notes, q.ResponseComment, q.CreatedAt, q.SentAt, q.RespondedAt,
            q.Lines.OrderBy(l => l.Position).Select(l => new QuoteLineDto(l.Description, l.Quantity, l.UnitPrice, l.LineTotal)).ToList()));
    }
}
