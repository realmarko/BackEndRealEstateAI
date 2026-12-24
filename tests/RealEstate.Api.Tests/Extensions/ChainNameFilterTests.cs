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
        var results = Named("Farmacia Lupita", "Super Lazos");

        Assert.Equal(results, ChainNameFilter.Apply("farmacia", results));
    }

    [Fact]
    public void Apply_KeepsOnlyOxxoForTheOxxoQuery()
    {
        var kept = ChainNameFilter.Apply("oxxo", Named("OXXO", "Oxxo Gas Norte", "Super Lazos", "Maxxoxxo")).Select(r => r.Name);

        Assert.Equal(new[] { "OXXO", "Oxxo Gas Norte" }, kept);
    }

    private class FakeDenue(params (string Term, string Name)[] registry) : IDenueService
    {
        public Task<List<DenueEstablishment>> ListNearbyAsync(string searchTerm, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default) =>
            Task.FromResult(Named(registry.Where(r => r.Term == searchTerm).Select(r => r.Name).ToArray()));

        public async Task<int> CountNearbyAsync(string searchTerm, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default) =>
            (await ListNearbyAsync(searchTerm, lat, lng, radiusMeters, cancellationToken)).Count;
    }

    private static async Task<IEnumerable<string>> Search(string query, params (string Term, string Name)[] registry) =>
        (await new FakeDenue(registry).ListChainAsync(query, 19, -98, 500)).Select(r => r.Name);

    [Fact]
    public async Task ListChainAsync_FindsTiendas3BRegisteredAsTresB()
    {
        var names = await Search("tienda 3b", ("tres b", "TIENDAS TRES B"), ("tres b", "TRES BURROS"), ("3b", "TIENDAS 3B"));

        Assert.Equal(new[] { "TIENDAS TRES B", "TIENDAS 3B" }, names);
    }

    [Fact]
    public async Task ListChainAsync_DropsOtherBusinessesAndOfficesNamed3B()
    {
        var names = await Search("tienda 3b", ("3b", "PAPELERIA 3B"), ("3b", "LAS 3B"), ("3b", "MINI SUPER 3B"),
            ("3b", "TIENDAS 3B OFICINAS"), ("tres b", "TIENDAS TRES B OFICINAS EJECUTIVAS"), ("tres b", "TIENDAS TRES B"));

        Assert.Equal(new[] { "TIENDAS TRES B" }, names);
    }

    [Fact]
    public async Task ListChainAsync_MergesEveryNameOfAConvenienceStore()
    {
        var names = await Search("tienda de conveniencia",
            ("tienda de conveniencia", "TIENDA DE CONVENIENCIA ONE STOP"), ("oxxo", "OXXO SUC 50MCC"), ("oxxo", "Super Lazos"),
            ("circle k", "CIRCLE K 4074"), ("7 eleven", "7-ELEVEN 1201"));

        Assert.Equal(new[] { "TIENDA DE CONVENIENCIA ONE STOP", "OXXO SUC 50MCC", "CIRCLE K 4074", "7-ELEVEN 1201" }, names);
    }

    [Fact]
    public async Task ListChainAsync_DropsUnrelatedMatchesAndRepeats()
    {
        Assert.Equal(new[] { "650656 NETO SAN MIGUELITO" }, await Search("tiendas neto",
            ("tiendas neto", "650656 NETO SAN MIGUELITO"), ("neto", "650656 NETO SAN MIGUELITO"), ("neto", "AMORTIGUADORES NETO")));
        Assert.Equal(new[] { "NETO TIENDAS SUPER PRECIO" }, await Search("tiendas neto", ("neto", "NETO TIENDAS SUPER PRECIO")));
        Assert.Equal(new[] { "0431 LA COMER" }, await Search("la comer", ("la comer", "0431 LA COMER"), ("la comer", "COCINA PARA LA COMERCIAL")));
    }

    [Fact]
    public async Task ListChainAsync_SearchesOtherQueriesAsTheyAre()
    {
        Assert.Equal(new[] { "Farmacia Lupita" }, await Search("farmacia", ("farmacia", "Farmacia Lupita")));
    }
}
