using RealEstate.Api.Extensions;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

public class VerifiedStoresTests
{
    private static DenueEstablishment Verified(string chain, double lat = 19.0) =>
        VerifiedStores.AsEstablishment(new VerifiedStore { ChainTerm = chain, Latitude = lat, Longitude = -98.2 });

    [Theory]
    [InlineData("bodega aurrera", "bodega aurrera", true)]
    [InlineData("tienda 3b", "tres b", true)]
    [InlineData("oxxo", "farmacia", false)]
    [InlineData("bara", "bar", false)]
    [InlineData("farmacias guadalajara", "farmacia", true)]
    [InlineData("domino's pizza", "dominos", true)]
    [InlineData("bodega aurrera", "bodega aurrera express", false)]
    public void Answers_only_searches_of_its_chain(string chain, string search, bool expected) =>
        Assert.Equal(expected, VerifiedStores.Answers(chain, search));

    [Theory]
    [InlineData("bodega aurrera")]
    [InlineData("bodega aurrera express")]
    [InlineData("oxxo")]
    public void Passes_the_chain_name_filter(string chain) =>
        Assert.Single(ChainNameFilter.Apply(chain, [Verified(chain)]));

    [Fact]
    public void Is_not_counted_twice_when_denue_already_has_the_store()
    {
        var registered = new DenueEstablishment("OXXO CENTRO", "Calle 1", null, 19.0, -98.2);

        var found = VerifiedStores.DropDuplicates([registered, Verified("oxxo", 19.0002), Verified("oxxo", 19.01)]);

        Assert.Equal(2, found.Count);
    }
}
