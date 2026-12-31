using System.Text.RegularExpressions;
using RealEstate.Api.Services;

namespace RealEstate.Api.Extensions;

// Google's Text Search matches a chain query loosely: "tienda 3b" can return any nearby shop.
// For the chains listed here, only results whose own name carries the brand are kept.
public static class ChainNameFilter
{
    // "3B" / "3 B" / "3-B" / "BBB" / "TRES B" (how DENUE registers the stores) as a whole token, so an address-like "13B" or "3Bis" doesn't count.
    private static readonly Regex Tiendas3B = new(
        @"(?<![\p{L}\p{N}])(3[\s-]?B|BBB|TRES[\s-]B)(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsTiendas3BStore(string name) =>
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

    private static Func<string, bool> Named(string pattern)
    {
        var regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        return regex.IsMatch;
    }

    // A 3B search also returns "PAPELERIA 3B", "LAS 3B" or the chain's offices (seen in DENUE), so
    // here the name has to be the store itself.
    private static readonly Func<string, bool> Tiendas3BRegistered = Named(
        @"^(\d+ )?(TIENDAS? (3[\s-]?B|BBB|TRES[\s-]B)(?![\p{L}\p{N}])(?!.*OFICINA)|(3[\s-]?B|BBB|TRES B)$)");
    private static readonly Func<string, bool> Neto = Named(@"^\d+ NETO\b|TIENDAS? NETO\b|^NETO TIENDAS?\b");
    private static readonly Func<string, bool> Bara = Named(@"\bTIENDAS? BARA\b|^(\d+ )?BARA\b");
    private static readonly Func<string, bool> LaComer = Named(@"^(\d+ ?)?LA COMER\b|TIENDAS? LA COMER\b");

    // DENUE does not register a chain under the name people use for it (3B is "TIENDAS TRES B", and
    // an Oxxo is not found as "tienda de conveniencia"), so these queries search every known name
    // and merge the answers. Each name carries the check its own results must pass; null keeps all.
    // Kept apart from Filters above, which also screens Google Places results, where the names differ.
    private static readonly Dictionary<string, (string Term, Func<string, bool>? Keep)[]> DenueSearches = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tienda 3b"] = [("tres b", Tiendas3BRegistered), ("3b", Tiendas3BRegistered)],
        ["Tiendas 3B"] = [("tres b", Tiendas3BRegistered), ("3b", Tiendas3BRegistered)],
        ["tienda de conveniencia"] =
        [
            ("tienda de conveniencia", null),
            ("oxxo", name => Oxxo.IsMatch(name)),
            ("circle k", Named(@"\bCIRCLE ?K\b")),
            ("7 eleven", Named(@"(?<!\d)7[\s-]?ELEVEN"))
        ],
        ["tiendas neto"] = [("tiendas neto", Neto), ("neto", Neto)],
        ["tiendas bara"] = [("tiendas bara", Bara), ("bara", Bara)],
        ["la comer"] = [("la comer", LaComer)]
    };

    /// <summary>DENUE establishments for a giro's or a layer's search term, under every name it goes by.</summary>
    public static async Task<List<DenueEstablishment>> ListChainAsync(
        this IDenueService denue, string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default)
    {
        if (!DenueSearches.TryGetValue(query, out var searches))
            return Apply(query, await denue.ListNearbyAsync(query, lat, lng, radiusMeters, cancellationToken));

        var found = await Task.WhenAll(searches.Select(async search =>
        {
            var results = await denue.ListNearbyAsync(search.Term, lat, lng, radiusMeters, cancellationToken);
            return search.Keep is null ? results : results.Where(r => search.Keep(r.Name)).ToList();
        }));
        // A store can answer to more than one of its names.
        // A verified store is added to each search on its own, so it can turn out to duplicate another's result.
        return VerifiedStores.DropDuplicates(found.SelectMany(results => results).Distinct().ToList());
    }

    // A query with no filter keeps every result.
    public static List<DenueEstablishment> Apply(string query, List<DenueEstablishment> results) =>
        Filters.TryGetValue(query, out var matches) ? results.Where(r => matches(r.Name)).ToList() : results;
}
