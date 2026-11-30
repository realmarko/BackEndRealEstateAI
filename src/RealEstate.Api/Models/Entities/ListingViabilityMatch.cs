namespace RealEstate.Api.Models.Entities;

// One row per (listing, giro) pair that cleared the 80% viability threshold — not a full cache of
// every BusinessTypeCriteria score, just the ones worth surfacing as a filterable match ("este
// terreno es apto para Oxxo, gasolinera y Tiendas 3B"). Computed by ListingViabilityMatchService
// right after a Land/Commercial listing is created or edited (see ListingsController.Create/
// Update), using the same ViabilityAnalysisService the on-demand report page calls — so this is a
// snapshot from publish/edit time, not live: a nearby DENUE registration appearing later won't
// retroactively update it until the listing is edited again.
public class ListingViabilityMatch
{
    public int Id { get; set; }
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    // BusinessTypeCriteria.Key, not its DisplayName — DisplayName is admin-editable and looked up
    // fresh at read time, so a later rename doesn't leave stale matches under an old label.
    public string BusinessTypeKey { get; set; } = string.Empty;

    // 80-100 only; ScoreBusinessAsync's full 0-100 range is never stored here.
    public int Score { get; set; }

    public DateTime ComputedAt { get; set; } = DateTime.UtcNow;
}
