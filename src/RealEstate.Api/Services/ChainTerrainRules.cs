using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

public record ChainTerrainDisqualifier(string Label, string Detail, string Reason);

// Conditions of the lot that rule it out for a chain, whatever else it has going for it. These
// come from what chains told us when shown the analysis, not from a regulation.
public static class ChainTerrainRules
{
    public const double RiverExclusionMeters = 50;

    // Chain formats that carry no brand name of their own in the catalog.
    private static readonly HashSet<string> UnbrandedChainKeys =
        ["gas_station", "pharmacy", "small_convenience_store", "bank_branch", "cedis_tiendas_3b"];

    public static bool IsChain(BusinessTypeCriteria criterion) =>
        !string.IsNullOrWhiteSpace(criterion.OwnBrandNames) || UnbrandedChainKeys.Contains(criterion.Key);

    // The giros an analysis must always check against Places when DENUE has nothing (the product
    // owner's list; convenience_store is where OXXO lives). Keep it no longer than
    // ViabilityAnalysisService.MaxPlacesCallsPerAnalysis, or the last ones stop being guaranteed.
    public static readonly IReadOnlyList<string> PriorityKeys = new[]
    {
        "tiendas_3b", "supermarket_bodega_aurrera", "aurrera_express", "convenience_store", "gas_station",
        "pizzeria_dominos", "pharmacy_guadalajara", "pharmacy_ahorro", "pharmacy_similares",
        "autozone"
    };

    // The order an analysis spends its Places budget in: the priority giros, the other chains, then
    // the rest. OrderBy is stable, so catalog order holds within each group.
    public static IEnumerable<BusinessTypeCriteria> BudgetOrder(IEnumerable<BusinessTypeCriteria> criteria) =>
        criteria.OrderBy(c => PriorityKeys.Contains(c.Key) ? 0 : IsChain(c) ? 1 : 2);

    // Only confirmed facts rule a lot out: an unknown street or surface never does.
    public static List<ChainTerrainDisqualifier> Evaluate(
        BusinessTypeCriteria criterion, NearbyWaterFeature? nearestRiver, bool? deadEnd, bool? hasPavedStreet)
    {
        var found = new List<ChainTerrainDisqualifier>();
        if (!IsChain(criterion)) return found;

        if (nearestRiver is { } river && river.DistanceMeters <= RiverExclusionMeters)
        {
            var name = river.Name ?? "un río";
            found.Add(new(
                "Cercanía a río",
                $"A {river.DistanceMeters:0} m de {name}: las cadenas descartan terrenos a {RiverExclusionMeters:0} m o menos de un río.",
                $"a {river.DistanceMeters:0} m de {name}"));
        }
        if (deadEnd == true)
        {
            found.Add(new("Tránsito de paso", "Calle cerrada: las cadenas no toman terrenos sin tránsito de paso.", "está en calle cerrada"));
        }
        if (hasPavedStreet == false)
        {
            found.Add(new("Calle pavimentada", "Calle de terracería: las cadenas no toman terrenos sin pavimento.", "la calle es de terracería"));
        }
        return found;
    }
}
