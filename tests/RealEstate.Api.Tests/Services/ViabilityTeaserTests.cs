using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

public class ViabilityTeaserTests
{
    [Fact]
    public void Keeps_three_giros_fit_chains_first_and_counts_the_rest()
    {
        static BusinessViabilityDto Giro(string key, int score, bool unverified = false, bool chain = false) =>
            new() { Key = key, Score = score, CompetitionUnverified = unverified, IsChain = chain };
        var analysis = new ViabilityAnalysisDto
        {
            Businesses = [Giro("unverified", 90, true), Giro("low", 10), Giro("top", 90), Giro("weak-chain", 79, chain: true), Giro("fit-chain", 80, chain: true)]
        };

        ViabilityTeaser.Trim(analysis);

        Assert.Equal(["fit-chain", "top", "unverified"], analysis.Businesses.Select(b => b.Key));
        Assert.Equal(2, analysis.HiddenBusinesses);
    }
}
