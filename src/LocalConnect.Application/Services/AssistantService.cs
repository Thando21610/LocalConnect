using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace LocalConnect.Application.Services;

/// <summary>
/// "What do you need?" search. The model only orders verified directory records; every fact shown to
/// the user comes from the database, and keyword matching answers when the model cannot.
/// </summary>
public sealed class AssistantService(IAppDbContext db, IRecommender recommender)
{
    private const int MaxCandidates = 40;
    private const int MaxResults = 5;

    public async Task<AssistantResponse> RecommendAsync(AssistantRequest request, CancellationToken ct)
    {
        new Validator().Text(request.Question, "question", 3, 300).ThrowIfInvalid();
        var question = request.Question.Trim();
        var words = question.ToLowerInvariant()
            .Split([' ', ',', '.', '?', '!', ';', ':'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 3).Distinct().Take(12).ToArray();

        var businesses = await db.Businesses.AsNoTracking().Include(b => b.Category).Listed()
            .OrderByDescending(b => b.UpdatedAt).Take(500).ToListAsync(ct);
        var ids = businesses.ConvertAll(b => b.Id);
        var items = (await db.CatalogueItems.AsNoTracking()
                .Where(i => ids.Contains(i.BusinessId) && i.IsActive && !i.IsArchived)
                .Select(i => new { i.BusinessId, i.Name })
                .ToListAsync(ct))
            .ToLookup(i => i.BusinessId, i => i.Name);

        var scored = businesses
            .Select(b =>
            {
                var text = string.Join(' ', [b.Name, b.Category!.Name, b.City, b.Description, .. items[b.Id]]);
                return (Business: b, Score: words.Count(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)));
            })
            .OrderByDescending(x => x.Score).ThenBy(x => x.Business.Name, StringComparer.Ordinal)
            .ToList();

        var candidates = scored.Take(MaxCandidates).Select(x => new AssistantCandidate(
            x.Business.Id,
            x.Business.Name,
            x.Business.Category!.Name,
            x.Business.City,
            x.Business.Description.Length > 200 ? x.Business.Description[..200] : x.Business.Description,
            items[x.Business.Id].Take(10).ToList())).ToList();

        var ranked = recommender.Enabled && candidates.Count > 0 ? await recommender.RankAsync(question, candidates, ct) : null;
        var usedAi = ranked is not null;
        var offered = candidates.Select(c => c.Id).ToHashSet();
        var chosen = (ranked ?? scored.Where(x => x.Score > 0).Select(x => x.Business.Id))
            .Where(offered.Contains).Distinct().Take(MaxResults).ToList();
        var results = chosen.Select(id => businesses.Single(b => b.Id == id))
            .Select(b => BusinessDto.From(b, includeReason: false)).ToList();
        var message = results.Count == 0
            ? "No verified business in the directory matches that yet. Try other words or browse the categories."
            : usedAi
                ? "Suggested from verified listings. Check the details with the business."
                : "Matched by keywords from verified listings.";
        return new AssistantResponse(usedAi, message, results);
    }
}
