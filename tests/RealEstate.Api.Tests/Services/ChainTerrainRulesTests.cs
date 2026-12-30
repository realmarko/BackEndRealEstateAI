using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

public class ChainTerrainRulesTests
{
    private static BusinessTypeCriteria Giro(string key, string? brand = null) =>
        new() { Key = key, DisplayName = key, DenueSearchTerm = key, OwnBrandNames = brand };

    private static NearbyWaterFeature River(double meters) => new("Río Atoyac", "river", meters);

    [Fact]
    public void River_within_50_meters_rules_out_a_chain()
    {
        var tiendas = Giro("tiendas_3b", "3B");

        Assert.Single(ChainTerrainRules.Evaluate(tiendas, River(50), false, true));
        Assert.Empty(ChainTerrainRules.Evaluate(tiendas, River(51), false, true));
    }

    [Fact]
    public void Closed_street_and_dirt_road_rule_out_a_chain()
    {
        Assert.Equal(2, ChainTerrainRules.Evaluate(Giro("gas_station"), null, true, false).Count);
    }

    [Fact]
    public void Unknown_street_data_rules_nothing_out()
    {
        Assert.Empty(ChainTerrainRules.Evaluate(Giro("bara", "BARA"), null, null, null));
    }

    [Fact]
    public void Other_businesses_are_not_affected()
    {
        Assert.Empty(ChainTerrainRules.Evaluate(Giro("single_family_house"), River(5), true, false));
    }

    [Fact]
    public void Priority_giros_come_first_then_chains_then_the_rest()
    {
        var criteria = new[] { Giro("spa"), Giro("bara", "BARA"), Giro("boutique"), Giro("gas_station"), Giro("tiendas_3b", "3B") };

        Assert.Equal(new[] { "gas_station", "tiendas_3b", "bara", "spa", "boutique" }, ChainTerrainRules.BudgetOrder(criteria).Select(c => c.Key));
    }

    [Fact]
    public void Every_priority_giro_fits_in_the_places_budget()
    {
        Assert.True(ChainTerrainRules.PriorityKeys.Count <= ViabilityAnalysisService.MaxPlacesCallsPerAnalysis);
    }
}
