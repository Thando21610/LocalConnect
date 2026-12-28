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
        if (includeInactive)
        {
            return await db.Categories.AsNoTracking()
                .OrderBy(c => c.Name)
                .Select(c => new CategoryDto(c.Id, c.Name, c.Slug, c.IsActive, db.Businesses.Count(b => b.CategoryId == c.Id)))
                .ToListAsync(ct);
        }

        var categories = await db.Categories.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .ToListAsync(ct);
        return categories.ConvertAll(CategoryDto.From);
    }

    public async Task<Page<BusinessDto>> SearchAsync(string? q, int? categoryId, string? location, int? page, int? pageSize, CancellationToken ct)
    {
        var (number, size) = Paging.Normalize(page, pageSize);
        var query = Filter(q, categoryId, location);
        var total = await query.CountAsync(ct);
        var now = Now;
        var rows = await query
            .Select(b => new { Business = b, Featured = db.Subscriptions.Any(s => s.BusinessId == b.Id && s.Featured && s.StartsAt <= now && s.EndsAt > now) })
            .OrderByDescending(x => x.Featured).ThenBy(x => x.Business.Name).ThenBy(x => x.Business.Id)
            .Skip((number - 1) * size).Take(size)
            .ToListAsync(ct);
        var categories = await CategoryNamesAsync(ct);
        var items = rows.ConvertAll(x => Public(x.Business, categories) with { Featured = x.Featured });
        return new Page<BusinessDto>(items, number, size, total);
    }

    /// <summary>Verified listings with a known position inside the radius, nearest first.</summary>
    public async Task<Page<BusinessDto>> NearbyAsync(NearbyRequest request, CancellationToken ct)
    {
        const double EarthRadiusKm = 6371.0088;
        const double Radian = Math.PI / 180;
        var radius = request.RadiusKm ?? 25;
        new Validator()
            .Check(request.Latitude is >= -90 and <= 90, "latitude", "Latitude is between -90 and 90.")
            .Check(request.Longitude is >= -180 and <= 180, "longitude", "Longitude is between -180 and 180.")
            .Check(radius is > 0 and <= 500, "radiusKm", "Choose a distance up to 500 km.")
            .ThrowIfInvalid();
        var (number, size) = Paging.Normalize(request.Page, request.PageSize);

        var lat = request.Latitude * Radian;
        var lng = request.Longitude * Radian;
        var cosLat = Math.Cos(lat);
        // Cheap latitude band first; the exact great-circle distance decides.
        var band = radius / 111.0;
        var south = request.Latitude - band;
        var north = request.Latitude + band;
        var now = Now;
        var query = Filter(request.Q, request.CategoryId, request.Location)
            .Where(b => b.Latitude != null && b.Longitude != null && b.Latitude >= south && b.Latitude <= north)
            .Select(b => new
            {
                Business = b,
                Featured = db.Subscriptions.Any(s => s.BusinessId == b.Id && s.Featured && s.StartsAt <= now && s.EndsAt > now),
                // Haversine; LEAST guards asin against rounding just above 1.
                Distance = 2 * EarthRadiusKm * Math.Asin(Math.Min(1.0, Math.Sqrt(
                    Math.Pow(Math.Sin(((b.Latitude!.Value * Radian) - lat) / 2), 2)
                    + (cosLat * Math.Cos(b.Latitude!.Value * Radian) * Math.Pow(Math.Sin(((b.Longitude!.Value * Radian) - lng) / 2), 2))))),
            })
            .Where(x => x.Distance <= radius);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.Distance).ThenBy(x => x.Business.Id).Skip((number - 1) * size).Take(size).ToListAsync(ct);
        var categories = await CategoryNamesAsync(ct);
        var items = rows.ConvertAll(x => Public(x.Business, categories) with { Featured = x.Featured, DistanceKm = Math.Round(x.Distance, 1) });
        return new Page<BusinessDto>(items, number, size, total);
    }

    private IQueryable<Business> Filter(string? q, int? categoryId, string? location)
    {
        var query = db.Businesses.AsNoTracking().Listed();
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

        return query;
    }

    private async Task<Dictionary<int, string>> CategoryNamesAsync(CancellationToken ct) =>
        await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);

    private static BusinessDto Public(Business b, Dictionary<int, string> categories) =>
        BusinessDto.From(b, includeReason: false) with { Category = categories.GetValueOrDefault(b.CategoryId, string.Empty) };

    public async Task<BusinessDetailDto> DetailAsync(Guid id, CancellationToken ct)
    {
        var business = await VerifiedAsync(id, ct);
        var items = await db.CatalogueItems.AsNoTracking()
            .Where(i => i.BusinessId == id && i.IsActive && !i.IsArchived)
            .OrderBy(i => i.Name)
            .ToListAsync(ct);
        var now = Now;
        var featured = await db.Subscriptions.AnyAsync(s => s.BusinessId == id && s.Featured && s.StartsAt <= now && s.EndsAt > now, ct);
        return new BusinessDetailDto(BusinessDto.From(business, includeReason: false) with { Featured = featured }, items.ConvertAll(ItemDto.From));
    }

    public async Task<IReadOnlyList<BusinessDto>> FavouritesAsync(Guid userId, CancellationToken ct)
    {
        var businesses = await db.Businesses.AsNoTracking().Include(b => b.Category)
            .Listed().Where(b => db.Favourites.Any(f => f.UserId == userId && f.BusinessId == b.Id))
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
        await db.Businesses.AsNoTracking().Include(b => b.Category).Listed()
            .SingleOrDefaultAsync(b => b.Id == id, ct)
        ?? throw AppException.NotFound("Business");
}

public static class BusinessQueries
{
    /// <summary>What the public may see and contact.</summary>
    public static IQueryable<Business> Listed(this IQueryable<Business> query) =>
        query.Where(b => b.Status == BusinessStatus.Verified && b.ArchivedAt == null);
}
