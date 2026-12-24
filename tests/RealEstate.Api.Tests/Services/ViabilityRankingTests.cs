using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Services;

namespace RealEstate.Api.Tests.Services;

public class ViabilityRankingTests
{
    private static BusinessViabilityDto Giro(string key, int score, bool isChain = false) =>
        new() { Key = key, Score = score, IsChain = isChain };

    [Fact]
    public void Rank_PutsFitChainsFirstThenEverythingByScore()
    {
        var ranked = ViabilityRanking.Rank(
        [
            Giro("gym", 100), Giro("oxxo", 0, true), Giro("bara", 75, true), Giro("waldos", 80, true),
            Giro("farmacia", 100, true), Giro("spa", 33)
        ]);

        Assert.Equal(new[] { "farmacia", "waldos", "gym", "bara", "spa", "oxxo" }, ranked.Select(b => b.Key));
    }

    [Fact]
    public void Top_KeepsPlacesForTheBestGirosThatAreNotChains()
    {
        var shown = ViabilityRanking.Top(
        [
            Giro("a", 100, true), Giro("b", 90, true), Giro("c", 80, true), Giro("house", 100), Giro("gym", 67), Giro("spa", 33)
        ], count: 3, keptForOthers: 1);

        Assert.Equal(new[] { "a", "b", "house" }, shown.Select(b => b.Key));
    }
}
