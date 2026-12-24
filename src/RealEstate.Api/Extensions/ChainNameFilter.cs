using System.Text.RegularExpressions;
using RealEstate.Api.Services;

namespace RealEstate.Api.Extensions;

// Google's Text Search matches a chain query loosely: "tienda 3b" can return any nearby shop.
// For the chains listed here, only results whose own name carries the brand are kept.
public static class ChainNameFilter
{
    // "3B" / "3 B" / "3-B" / "BBB" as a whole token, so an address-like "13B" or "3Bis" doesn't count.
    private static readonly Regex Tiendas3B = new(
        @"(?<![\p{L}\p{N}])(3[\s-]?B|BBB)(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static bool IsTiendas3BStore(string name) =>
        // The chain's own distribution centers carry the brand but aren't a store that competes.
        Tiendas3B.IsMatch(name) && !name.Contains("cedis", StringComparison.OrdinalIgnoreCase);

    private static readonly Regex Oxxo = new(
        @"(?<![\p{L}\p{N}])OXXO(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex AutoZone = new(
        @"AUTO ?ZONE",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Both formats share the brand, so each pattern has to leave the other one out. Anchored at the
    // start: DENUE also registers e.g. a bank branch named after the store it sits in. "ESPRESS" is a
    // real misspelling in DENUE.
    public const string BodegaAurreraPattern = @"^(MI )?BODEGA AURRERA(?! E[XS]PRESS)";
    public const string AurreraExpressPattern = @"^((MI )?BODEGA )?AURRERA E[XS]PRESS";

    private static readonly Regex BodegaAurrera = new(
        BodegaAurreraPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex AurreraExpress = new(
        AurreraExpressPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Keys are the text queries GeomarketingController sends: places-count's and poi-category's.
    private static readonly Dictionary<string, Func<string, bool>> Filters = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tienda 3b"] = IsTiendas3BStore,
        ["Tiendas 3B"] = IsTiendas3BStore,
        ["oxxo"] = name => Oxxo.IsMatch(name),
        ["autozone"] = name => AutoZone.IsMatch(name),
        ["bodega aurrera"] = name => BodegaAurrera.IsMatch(name),
        ["bodega aurrera express"] = name => AurreraExpress.IsMatch(name)
    };

    // A query with no filter keeps every result.
    public static List<DenueEstablishment> Apply(string query, List<DenueEstablishment> results) =>
        Filters.TryGetValue(query, out var matches) ? results.Where(r => matches(r.Name)).ToList() : results;
}
