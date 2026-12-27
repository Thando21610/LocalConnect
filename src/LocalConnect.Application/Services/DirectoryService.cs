using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Common;
using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;

namespace LocalConnect.Application.Services;

/// <summary>Public discovery plus the signed-in customer's saved businesses and reports.</summary>
public sealed class DirectoryService(IAppDbContext db, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<CategoryDto>> CategoriesAsync(bool includeInactive, CancellationToken ct)
    {
        var categories = await db.Categories.AsNoTracking()
            .Where(c => includeInactive || c.IsActive)
            .OrderBy(c => c.Name)
            .ToListAsync(ct);
        return categories.ConvertAll(CategoryDto.From);
    }

    public async Task<Page<BusinessDto>> SearchAsync(string? q, int? categoryId, string? location, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Paging.Normalize(page, pageSize);
        var query = db.Businesses.AsNoTracking().Include(b => b.Category).Where(b => b.Status == BusinessStatus.Verified);

        if (categoryId is not null)
            query = query.Where(b => b.CategoryId == categoryId);

        if (!string.IsNullOrWhiteSpace(location))
        {
            var place = Clean.Contains(location.ToLowerInvariant());
#pragma warning disable CA1304, CA1311, CA1862 // Translated to SQL lower(); culture overloads do not translate.
            query = query.Where(b => EF.Functions.Like(b.City.ToLower(), place, "\\")
                || (b.Address != null && EF.Functions.Like(b.Address.ToLower(), place, "\\")));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = Clean.Contains(q.ToLowerInvariant());
            query = query.Where(b => EF.Functions.Like(b.Name.ToLower(), term, "\\")
                || EF.Functions.Like(b.Description.ToLower(), term, "\\")
                || EF.Functions.Like(b.Category!.Name.ToLower(), term, "\\")
                || db.CatalogueItems.Any(i => i.BusinessId == b.Id && i.IsActive && !i.IsArchived
                    && EF.Functions.Like(i.Name.ToLower(), term, "\\")));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(b => b.Name).ThenBy(b => b.Id).Skip((number - 1) * size).Take(size).ToListAsync(ct);
        return new Page<BusinessDto>(items.ConvertAll(b => BusinessDto.From(b, includeReason: false)), number, size, total);
    }

    public async Task<BusinessDetailDto> DetailAsync(Guid id, CancellationToken ct)
    {
        var business = await VerifiedAsync(id, ct);
        var items = await db.CatalogueItems.AsNoTracking()
            .Where(i => i.BusinessId == id && i.IsActive && !i.IsArchived)
            .OrderBy(i => i.Name)
            .ToListAsync(ct);
        return new BusinessDetailDto(BusinessDto.From(business, includeReason: false), items.ConvertAll(ItemDto.From));
    }

    public async Task<IReadOnlyList<BusinessDto>> FavouritesAsync(Guid userId, CancellationToken ct)
    {
        var businesses = await db.Businesses.AsNoTracking().Include(b => b.Category)
            .Where(b => b.Status == BusinessStatus.Verified && db.Favourites.Any(f => f.UserId == userId && f.BusinessId == b.Id))
            .OrderBy(b => b.Name)
            .ToListAsync(ct);
        return businesses.ConvertAll(b => BusinessDto.From(b, includeReason: false));
    }

    public async Task SetFavouriteAsync(Guid userId, Guid businessId, bool saved, CancellationToken ct)
    {
        var existing = await db.Favourites.SingleOrDefaultAsync(f => f.UserId == userId && f.BusinessId == businessId, ct);
        if (saved && existing is null)
        {
            await VerifiedAsync(businessId, ct);
            db.Favourites.Add(new Favourite { UserId = userId, BusinessId = businessId, CreatedAt = Now });
        }
        else if (!saved && existing is not null)
        {
            db.Favourites.Remove(existing);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task ReportAsync(Guid userId, Guid businessId, ReportRequest request, CancellationToken ct)
    {
        new Validator().Text(request.Reason, "reason", 5, 1000).ThrowIfInvalid();
        await VerifiedAsync(businessId, ct);
        if (await db.Reports.AnyAsync(r => r.BusinessId == businessId && r.ReporterId == userId && r.Status == ReportStatus.Open, ct))
            throw AppException.Conflict("You already have an open report for this business.");

        db.Reports.Add(new ModerationReport { BusinessId = businessId, ReporterId = userId, Reason = request.Reason.Trim(), CreatedAt = Now });
        await db.SaveChangesAsync(ct);
    }

    private async Task<Business> VerifiedAsync(Guid id, CancellationToken ct) =>
        await db.Businesses.AsNoTracking().Include(b => b.Category)
            .SingleOrDefaultAsync(b => b.Id == id && b.Status == BusinessStatus.Verified, ct)
        ?? throw AppException.NotFound("Business");
}
