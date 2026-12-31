using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

// DENUE plus the stores verified by hand, so every count, score and map layer sees both.
public class VerifiedStoreDenueService : IDenueService
{
    private readonly IDenueService _denue;
    // A factory: lookups for several giros run at the same time.
    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;

    public VerifiedStoreDenueService(IDenueService denue, IDbContextFactory<ApplicationDbContext> dbContextFactory)
    {
        _denue = denue;
        _dbContextFactory = dbContextFactory;
    }

    public async Task<int> CountNearbyAsync(string searchTerm, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default)
        => (await ListNearbyAsync(searchTerm, lat, lng, radiusMeters, cancellationToken)).Count;

    public async Task<List<DenueEstablishment>> ListNearbyAsync(string searchTerm, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default)
    {
        var registered = await _denue.ListNearbyAsync(searchTerm, lat, lng, radiusMeters, cancellationToken);

        // A rough box first; the real radius is checked below. One degree is at least 100 km here.
        var span = radiusMeters / 100_000.0;
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var nearby = await db.VerifiedStores.AsNoTracking()
            .Where(s => s.Latitude >= lat - span && s.Latitude <= lat + span && s.Longitude >= lng - span && s.Longitude <= lng + span)
            .ToListAsync(cancellationToken);

        var verified = nearby
            .Where(s => VerifiedStores.Answers(s.ChainTerm, searchTerm)
                && GeoFactory.DistanceMeters(lat, lng, s.Latitude, s.Longitude) <= radiusMeters)
            .Select(VerifiedStores.AsEstablishment)
            .ToList();

        return verified.Count == 0 ? registered : VerifiedStores.DropDuplicates(registered.Concat(verified).ToList());
    }
}

public static class VerifiedStores
{
    private const string Marker = "tienda verificada";
    // Closer than this to a registered store of the same search, it is that same store.
    private const int SameStoreMeters = 80;

    // Whether a store of this chain answers a DENUE search. DENUE registers 3B as "Tiendas Tres B".
    public static bool Answers(string chainTerm, string searchTerm) =>
        // Whole words ("bar" is not inside "bara"), with a plural: "farmacia" finds "farmacias".
        Regex.IsMatch(Plain(chainTerm), $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(Plain(searchTerm))}s?(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
        || (Is3B(chainTerm) && searchTerm is "tres b" or "3b");

    // DENUE writes names without apostrophes, and is searched that way.
    private static string Plain(string term) => term.Replace("'", "").Replace("’", "");

    private static bool Is3B(string chainTerm) => chainTerm.Contains("3b", StringComparison.OrdinalIgnoreCase);

    // Named after the chain, not the free-text name, so the chain name filters keep it.
    public static DenueEstablishment AsEstablishment(VerifiedStore store) => new(
        Is3B(store.ChainTerm) ? "TIENDAS TRES B" : store.ChainTerm.ToUpperInvariant(),
        Marker, null, store.Latitude, store.Longitude);

    public static bool IsVerified(DenueEstablishment establishment) => establishment.Street == Marker;

    // A verified store is left out when the other source already has one right there.
    public static List<DenueEstablishment> DropDuplicates(List<DenueEstablishment> found)
    {
        var registered = found.Where(e => e.Street != Marker).ToList();
        return found
            .Where(e => e.Street != Marker
                || !registered.Any(r => GeoFactory.DistanceMeters(r.Lat, r.Lng, e.Lat, e.Lng) <= SameStoreMeters))
            .ToList();
    }
}
