using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

// Shared by ListingsController.Create/Update (recompute right after a listing is published or
// edited) and ListingViabilityReportsController.BackfillViabilityMatches (admin bulk recompute) —
// both need the exact same analyze-and-replace-matches logic and lot-context mapping.
public static class ViabilityMatchRecomputer
{
    // 80, not some other cutoff — the user's own ask ("terrenos que en el análisis de viabilidad
    // comercial quedan con 80% o más") is the one place this threshold is specified; nothing in
    // BusinessTypeCriteria itself suggests a number, so this is deliberately NOT read from there.
    private const int ViabilityMatchThreshold = 80;

    public static ViabilityLotContext BuildLotContext(Listing listing) => new(
        FrontageMeters: (double?)listing.FrontageWidthMeters,
        LotSizeSqm: (double?)listing.LotSizeSqm,
        IsCornerLot: listing.IsCornerLot,
        HasPavedStreet: listing.HasPavedStreet,
        HasVehicleAccess: listing.HasVehicleAccess,
        LandUseCategoryName: listing.LandUseCategory?.Name,
        HasPotableWater: listing.HasPotableWater,
        HasDrainage: listing.HasDrainage,
        HasElectricity: listing.HasElectricity,
        Topography: listing.Topography,
        IsFloodRiskZone: listing.IsFloodRiskZone,
        IsFreeOfLiens: listing.IsFreeOfLiens,
        HasPropertyTaxDebt: listing.HasPropertyTaxDebt,
        HasWaterDebt: listing.HasWaterDebt,
        PrimaryVialidadType: listing.PrimaryVialidadType,
        CusCoefficient: (double?)listing.CusCoefficient,
        StreetFrontageCount: listing.StreetFrontageCount,
        MaxHeightMeters: (double?)listing.MaxHeightMeters,
        ParkingSpaces: listing.ParkingSpaces,
        LotShape: listing.LotShape,
        AccessPointLatitude: listing.AccessPointLatitude,
        AccessPointLongitude: listing.AccessPointLongitude,
        IsDeadEndStreet: listing.IsDeadEndStreet);

    // Best-effort, same reasoning as NotifySavedSearchesAsync/SendFactSheetPdfAsync in
    // ListingsController: the listing is already saved, so a failure in this fan-out (the same
    // DENUE/Overpass/Google Routes calls the on-demand viability-report page makes) must never
    // turn a successful publish/edit into an error response. Deliberately catches everything, not
    // a filtered list — same reasoning as those callers' own catch-all.
    //
    // Replaces every stored match for this listing rather than diffing adds/updates/removes
    // separately — simpler, and cheap at this scale (at most one row per BusinessTypeCriteria row,
    // ~25 today).
    // Static + explicit db/viabilityAnalysis/logger params (not a controller's own scoped fields)
    // so BackfillViabilityMatches can call this from a background Task running in its own DI scope,
    // well after the controller instance that started it (and the HTTP request's own scoped db)
    // has already been disposed.
    public static async Task<bool> RecomputeAsync(
        ApplicationDbContext db,
        IViabilityAnalysisService viabilityAnalysis,
        ILogger logger,
        Listing listing,
        CancellationToken cancellationToken)
    {
        try
        {
            // Cleanup runs regardless of eligibility: an edit that changes PropertyType away from
            // Land/Commercial (e.g. to House) must still drop whatever matches an earlier, eligible
            // version of this listing had — otherwise they'd linger forever and keep this listing
            // showing up under a "viable para X" filter it no longer qualifies for.
            var existing = await db.ListingViabilityMatches.Where(m => m.ListingId == listing.Id).ToListAsync(cancellationToken);
            db.ListingViabilityMatches.RemoveRange(existing);

            if (listing.IsCommercialViabilityEligible())
            {
                var analysis = await viabilityAnalysis.AnalyzeAsync(listing.Latitude, listing.Longitude, BuildLotContext(listing), cancellationToken);
                foreach (var business in analysis.Businesses.Where(b => b.Score >= ViabilityMatchThreshold))
                {
                    db.ListingViabilityMatches.Add(new ListingViabilityMatch
                    {
                        ListingId = listing.Id,
                        BusinessTypeKey = business.Key,
                        Score = business.Score
                    });
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to recompute viability matches for listing {ListingId}", listing.Id);
            return false;
        }
    }
}
