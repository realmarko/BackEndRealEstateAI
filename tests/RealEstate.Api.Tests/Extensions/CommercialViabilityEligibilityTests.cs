using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Tests.Extensions;

public class CommercialViabilityEligibilityTests
{
    private static Listing Listing(PropertyType type, decimal? lotSizeSqm) => new()
    {
        PropertyType = type,
        LotSizeSqm = lotSizeSqm,
        ViabilityMatches = [new ListingViabilityMatch { BusinessTypeKey = "farmacia" }]
    };

    [Theory]
    [InlineData(PropertyType.House, 200, true)]
    [InlineData(PropertyType.House, 199, false)]
    [InlineData(PropertyType.House, null, false)]
    [InlineData(PropertyType.Condo, 150, false)]
    [InlineData(PropertyType.Land, 50, true)]
    [InlineData(PropertyType.Land, null, true)]
    public void HousesNeedAMinimumLotSize(PropertyType type, int? lotSizeSqm, bool expected) =>
        Assert.Equal(expected, Listing(type, lotSizeSqm).IsCommercialViabilityEligible());

    [Fact]
    public void StoredMatchesOfASmallHouseStopShowingInSearch()
    {
        var query = new[] { Listing(PropertyType.House, 120), Listing(PropertyType.House, 250) }
            .AsQueryable()
            .ApplyFilters(new ListingSearchQuery { ViableForBusinessType = "farmacia" });

        Assert.Equal(250, Assert.Single(query).LotSizeSqm);
    }
}
