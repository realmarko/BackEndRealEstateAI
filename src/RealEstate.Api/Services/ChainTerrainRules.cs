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
