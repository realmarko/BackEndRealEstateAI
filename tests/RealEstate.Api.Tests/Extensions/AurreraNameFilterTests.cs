using RealEstate.Api.Extensions;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Extensions;

public class AurreraNameFilterTests
{
    private static List<string> Filter(string query, params string[] names) =>
        ChainNameFilter.Apply(query, names.Select(n => new DenueEstablishment(n, null, null, 19, -98)).ToList())
            .Select(r => r.Name).ToList();

    private static readonly string[] Names =
    [
        "BODEGA AURRERA 3793",
        "Mi Bodega Aurrera",
        "BODEGA AURRERA EXPRESS COAPAN",
        "BODEGA AURRERA ESPRESS",
        "BANCO INBURSA BODEGA AURRERA XONACA"
    ];

    [Fact]
    public void Bodega_leaves_out_express_and_businesses_named_after_the_store() =>
        Assert.Equal(["BODEGA AURRERA 3793", "Mi Bodega Aurrera"], Filter("bodega aurrera", Names));

    [Fact]
    public void Express_keeps_only_the_express_format() =>
        Assert.Equal(["BODEGA AURRERA EXPRESS COAPAN", "BODEGA AURRERA ESPRESS"], Filter("bodega aurrera express", Names));
}
