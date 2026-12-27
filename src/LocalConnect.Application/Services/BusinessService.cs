using System.Net.Mail;
using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Common;
using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;

namespace LocalConnect.Application.Services;

/// <summary>BizAssist. Every method resolves the business from the signed-in owner, never from client input.</summary>
public sealed class BusinessService(IAppDbContext db, TimeProvider clock, BillingService billing)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<BusinessDto> ProfileAsync(Guid ownerId, CancellationToken ct) =>
        BusinessDto.From(await OwnedAsync(ownerId, ct));

    public async Task<BusinessDto> CreateAsync(Guid ownerId, BusinessRequest request, CancellationToken ct)
    {
        var business = await AddAsync(ownerId, request, ct);
        await db.SaveChangesAsync(ct);
        return BusinessDto.From(await OwnedAsync(business.OwnerId, ct));
    }

    /// <summary>Validates and tracks a new listing without saving, for owners and administrators.</summary>
    public async Task<Business> AddAsync(Guid ownerId, BusinessRequest request, CancellationToken ct)
    {
        await ValidateAsync(request, null, ct);
        if (await db.Businesses.AnyAsync(b => b.OwnerId == ownerId, ct))
            throw AppException.Conflict("This account already has a business profile.");

        var business = new Business
        {
            OwnerId = ownerId,
            Name = string.Empty,
            Description = string.Empty,
            City = string.Empty,
            Status = BusinessStatus.Pending,
            CreatedAt = Now,
        };
        Apply(business, request);
        db.Businesses.Add(business);
        return business;
    }

    public async Task<BusinessDto> UpdateAsync(Guid ownerId, BusinessRequest request, CancellationToken ct)
    {
        var business = await EditableAsync(ownerId, ct);
        await ValidateAsync(request, business.CategoryId, ct);
        var renamed = business.Name != request.Name.Trim();
        Apply(business, request);
        // A rejected listing is resubmitted by editing it, and a renamed one is checked again.
        // Suspension is only lifted by an administrator.
        if (business.Status == BusinessStatus.Rejected || (business.Status == BusinessStatus.Verified && renamed))
        {
            business.Status = BusinessStatus.Pending;
            business.StatusReason = null;
        }

        await db.SaveChangesAsync(ct);
        return BusinessDto.From(await OwnedAsync(ownerId, ct));
    }

    public async Task<IReadOnlyList<ItemDto>> ItemsAsync(Guid ownerId, CancellationToken ct)
    {
        var business = await OwnedAsync(ownerId, ct);
        var items = await db.CatalogueItems.AsNoTracking()
            .Where(i => i.BusinessId == business.Id && !i.IsArchived)
            .OrderBy(i => i.Name)
            .ToListAsync(ct);
        return items.ConvertAll(ItemDto.From);
    }

    public async Task<ItemDto> SaveItemAsync(Guid ownerId, Guid? itemId, ItemRequest request, CancellationToken ct)
    {
        ValidateItem(request);
        var business = await EditableAsync(ownerId, ct);
        if (itemId is null)
        {
            // Locked so concurrent requests cannot both take the last slot of a plan.
            await using var transaction = await db.BeginLockedAsync(LockKeys.Billing, ct);
            var entitlements = await billing.EntitlementsAsync(business.Id, ct);
            if (entitlements.MaxCatalogueItems is { } max && entitlements.CatalogueItems >= max)
                throw AppException.Forbidden($"Your plan allows {max} listed items. Archive one or upgrade under Subscription.");
            var created = await WriteItemAsync(business.Id, null, request, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return ItemDto.From(created);
        }

        var item = await WriteItemAsync(business.Id, itemId, request, ct);
        await db.SaveChangesAsync(ct);
        return ItemDto.From(item);
    }

    public static void ValidateItem(ItemRequest request) =>
        new Validator()
            .Text(request.Name, "name", 2, 120)
            .Optional(request.Description, "description", 2000)
            .Optional(request.Unit, "unit", 30)
            .Check(Enum.IsDefined(request.Type), "type", "Choose service or product.")
            .Check(request.Price is null or >= 0 and <= 100_000_000, "price", "Enter a price of zero or more.")
            .ThrowIfInvalid();

    /// <summary>Tracks an item change without saving. The caller has already authorised the business.</summary>
    public async Task<CatalogueItem> WriteItemAsync(Guid businessId, Guid? itemId, ItemRequest request, CancellationToken ct)
    {
        CatalogueItem item;
        if (itemId is null)
        {
            item = new CatalogueItem { BusinessId = businessId, Name = string.Empty, CreatedAt = Now };
            db.CatalogueItems.Add(item);
        }
        else
        {
            item = await ItemAsync(businessId, itemId.Value, ct);
        }

        item.Type = request.Type;
        item.Name = request.Name.Trim();
        item.Description = Clean.Trimmed(request.Description);
        item.Price = request.Price is null ? null : Math.Round(request.Price.Value, 2);
        item.Unit = Clean.Trimmed(request.Unit);
        item.IsActive = request.IsActive;
        return item;
    }

    public async Task ArchiveItemAsync(Guid ownerId, Guid itemId, CancellationToken ct)
    {
        var business = await EditableAsync(ownerId, ct);
        var item = await ItemAsync(business.Id, itemId, ct);
        item.IsArchived = true;
        item.IsActive = false;
        await db.SaveChangesAsync(ct);
    }

    public async Task<DashboardDto> DashboardAsync(Guid ownerId, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().Include(b => b.Category).SingleOrDefaultAsync(b => b.OwnerId == ownerId, ct);
        if (business is null)
            return new DashboardDto(null, 0, 0, 0, 0, 0, 0, 0);

        var id = business.Id;
        var now = Now;
        var quotes = db.Quotes.Where(q => q.BusinessId == id);
        return new DashboardDto(
            BusinessDto.From(business),
            await db.CatalogueItems.CountAsync(i => i.BusinessId == id && i.IsActive && !i.IsArchived, ct),
            await db.Enquiries.CountAsync(e => e.BusinessId == id && e.Status == EnquiryStatus.New, ct),
            await db.Enquiries.CountAsync(e => e.BusinessId == id && e.Status != EnquiryStatus.Closed, ct),
            await quotes.CountAsync(q => q.Status == QuoteStatus.Draft, ct),
            await quotes.CountAsync(q => q.Status == QuoteStatus.Sent && q.ValidUntil >= now, ct),
            await quotes.CountAsync(q => q.Status == QuoteStatus.Accepted, ct),
            await quotes.Where(q => q.Status == QuoteStatus.Accepted).SumAsync(q => q.Total, ct));
    }

    private async Task<Business> EditableAsync(Guid ownerId, CancellationToken ct)
    {
        var business = await OwnedAsync(ownerId, ct);
        return business.ArchivedAt is null
            ? business
            : throw AppException.Forbidden("This listing has been removed by an administrator.");
    }

    private async Task<CatalogueItem> ItemAsync(Guid businessId, Guid itemId, CancellationToken ct) =>
        await db.CatalogueItems.SingleOrDefaultAsync(i => i.Id == itemId && i.BusinessId == businessId && !i.IsArchived, ct)
        ?? throw AppException.NotFound("Item");

    private async Task<Business> OwnedAsync(Guid ownerId, CancellationToken ct) =>
        await db.Businesses.Include(b => b.Category).SingleOrDefaultAsync(b => b.OwnerId == ownerId, ct)
        ?? throw AppException.NotFound("Business profile");

    /// <param name="currentCategory">A listing may keep its category after it is deactivated.</param>
    public async Task ValidateAsync(BusinessRequest r, int? currentCategory, CancellationToken ct)
    {
        var categoryOk = await db.Categories.AnyAsync(c => c.Id == r.CategoryId && (c.IsActive || c.Id == currentCategory), ct);
        var website = Clean.Trimmed(r.Website);
        var email = Clean.Trimmed(r.Email);
        new Validator()
            .Check(categoryOk, "categoryId", "Choose a category.")
            .Check((r.Latitude is null) == (r.Longitude is null), "latitude", "Give both latitude and longitude, or neither.")
            .Check(r.Latitude is null or >= -90 and <= 90, "latitude", "Latitude is between -90 and 90.")
            .Check(r.Longitude is null or >= -180 and <= 180, "longitude", "Longitude is between -180 and 180.")
            .Text(r.Name, "name", 2, 120)
            .Text(r.Description, "description", 10, 2000)
            .Text(r.City, "city", 2, 80)
            .Optional(r.Address, "address", 200)
            .Optional(r.Phone, "phone", 30)
            .Optional(r.OpeningHours, "openingHours", 300)
            .Check(email is null || (email.Length <= 254 && MailAddress.TryCreate(email, out _)), "email", "Enter a valid email address.")
            .Check(
                website is null || (website.Length <= 200 && Uri.TryCreate(website, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)),
                "website",
                "Enter a full web address starting with https://")
            .ThrowIfInvalid();
    }

    public void Apply(Business b, BusinessRequest r)
    {
        b.CategoryId = r.CategoryId;
        b.Latitude = r.Latitude;
        b.Longitude = r.Longitude;
        b.Name = r.Name.Trim();
        b.Description = r.Description.Trim();
        b.City = r.City.Trim();
        b.Address = Clean.Trimmed(r.Address);
        b.Phone = Clean.Trimmed(r.Phone);
        b.Email = Clean.Trimmed(r.Email);
        b.Website = Clean.Trimmed(r.Website);
        b.OpeningHours = Clean.Trimmed(r.OpeningHours);
        b.UpdatedAt = Now;
    }
}
