using RealEstate.Api.Models.DTOs;

namespace RealEstate.Api.Services;

// Cache-key/duration for the viability-preview analysis cached in IMemoryCache by
// ListingViabilityReportsController. Shared with ListingsController's Update/UpdateLocation,
// which must invalidate the same key after an edit that could change the analysis (location, lot
// characteristics) or ownership — kept here so the two controllers can never drift to different
// key formats for the same cache entry.
public static class ViabilityPreviewCache
{
    public static readonly TimeSpan Duration = TimeSpan.FromHours(6);

    public static string Key(Guid listingId) => $"viability-preview:{listingId}";

    // Anonymous visitors get a teaser made without Google, never shared with registered ones.
    public static string AnonymousKey(Guid listingId, DateTime updatedAt) => $"{Key(listingId)}:anon:{updatedAt.Ticks}";

    // The one-giro variants carry the listing's UpdatedAt, so editing it leaves them behind without anyone
    // having to know every giro to remove.
    public static string GiroKey(Guid listingId, DateTime updatedAt, string giro) => $"{Key(listingId)}:giro:{giro}:{updatedAt.Ticks}";
}

// What an anonymous visitor gets of the analysis: a few giros, trimmed here so the rest never leaves the
// server. Ranked like the full page: chains that fit go first, then by score; on a tie, the verified one.
public static class ViabilityTeaser
{
    public const int Giros = 3;
    private const int FitScore = 80; // the frontend's FIT_SCORE

    public static ViabilityAnalysisDto Trim(ViabilityAnalysisDto analysis)
    {
        var shown = analysis.Businesses
            .OrderByDescending(b => b.IsChain && b.Score >= FitScore)
            .ThenByDescending(b => b.Score)
            .ThenBy(b => b.CompetitionUnverified)
            .Take(Giros)
            .ToList();
        analysis.HiddenBusinesses = analysis.Businesses.Count - shown.Count;
        analysis.Businesses = shown;
        return analysis;
    }
}
