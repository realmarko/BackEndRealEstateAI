using RealEstate.Api.Extensions;
using RealEstate.Api.Services;

namespace RealEstate.Api.Tests.Extensions;

public class ChainNameFilterTests
{
    private static List<DenueEstablishment> Named(params string[] names) =>
        names.Select(n => new DenueEstablishment(n, null, null, 19, -98)).ToList();

    [Theory]
    [InlineData("tienda 3b")]
    [InlineData("Tiendas 3B")]
    public void Apply_KeepsOnlyTiendas3BStores(string query)
    {
        var results = Named("Tiendas 3B", "Tienda 3b Ocotlán", "3-B", "Tiendas 3 B", "3B", "Tiendas BBB", "OXXO", "Abarrotes 13B", "Refacciones 3Bis", "CEDIS Tiendas 3B");

        var kept = ChainNameFilter.Apply(query, results).Select(r => r.Name);

        Assert.Equal(new[] { "Tiendas 3B", "Tienda 3b Ocotlán", "3-B", "Tiendas 3 B", "3B", "Tiendas BBB" }, kept);
    }

    [Fact]
    public void Apply_LeavesOtherQueriesUntouched()
    {
        var results = Named("OXXO", "Super Lazos");

        Assert.Equal(results, ChainNameFilter.Apply("OXXO", results));
    }
}
