using RealEstate.Api.Models.DTOs;

namespace RealEstate.Api.Services;

// The order giros are shown in. Keep in step with the frontend's rankBusinesses (listing.model.ts).
public static class ViabilityRanking
{
    // From this score up a lot counts as fit for a giro ("Apto para").
    public const int FitThreshold = 80;

    // Chains the lot is fit for go first, since they are who buys it; then everything by score.
    public static List<BusinessViabilityDto> Rank(IEnumerable<BusinessViabilityDto> businesses) =>
        businesses
            .OrderByDescending(b => b.IsChain && b.Score >= FitThreshold)
            .ThenByDescending(b => b.Score)
            .ToList();

    // The first `count` of that order for a report with limited room, keeping places for the best
    // giros that are not chains: a good lot can be fit for more chains than the report shows.
    public static List<BusinessViabilityDto> Top(IEnumerable<BusinessViabilityDto> businesses, int count, int keptForOthers)
    {
        var ranked = Rank(businesses);
        var others = ranked.Where(b => !b.IsChain).Take(keptForOthers).ToList();
        var shown = others.Concat(ranked.Except(others).Take(count - others.Count)).ToHashSet();
        return ranked.Where(shown.Contains).ToList();
    }
}
