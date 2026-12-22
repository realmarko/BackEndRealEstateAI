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
}
