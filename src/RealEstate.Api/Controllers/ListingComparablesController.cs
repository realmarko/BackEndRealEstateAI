using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

// Split out of ListingsController (2026-12-22 maintainability pass): everything here answers
// "how does this listing/area compare to others", never creates or mutates a Listing row. Same
// "api/listings" route prefix as ListingsController — these are still /api/listings/... URLs as
// far as any caller is concerned, only the C# class that handles them changed.
[ApiController]
[Route("api/listings")]
public class ListingComparablesController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IOwnerAgentLookupService _ownerAgentLookup;

    public ListingComparablesController(ApplicationDbContext db, IOwnerAgentLookupService ownerAgentLookup)
    {
        _db = db;
        _ownerAgentLookup = ownerAgentLookup;
    }

    // Comparative-market-analysis: an agent draws an area on the map (same freehand shape the
    // map's own area-search already uses) and gets back price-per-sqft/days-on-market stats for
    // active, priced listings inside it, split sale vs. rent, plus a capped comparables list.
    // Open to anonymous visitors like Search/GetById on ListingsController — nothing here is
    // agent-only data, just a different view of the same public listings.
    [HttpPost("cma")]
    public async Task<ActionResult<CmaResultDto>> Cma(CmaRequestDto dto)
    {
        // Matches GeoFactory.CreatePolygon's own floor, checked here too so the error message
        // names the actual field instead of a generic unhandled-exception 500.
        if (dto.Points.Count < 3)
            return BadRequest(new { message = "At least 3 points are required to define an area." });
        // A pathologically large polygon (or a client bug sending way more vertices than any
        // real hand-drawn shape would) shouldn't get to spend unbounded CPU building/querying
        // it — nothing legitimate needs this many points for one map-drawn area.
        if (dto.Points.Count > 500)
            return BadRequest(new { message = "Area has too many points (max 500)." });

        foreach (var point in dto.Points)
        {
            var latLngError = GeoValidation.ValidateLatLng(point.Lat, point.Lng);
            if (latLngError is not null) return BadRequest(new { message = latLngError });
        }

        Geometry area;
        try
        {
            area = GeoFactory.CreatePolygon(dto.Points.Select(p => (p.Lat, p.Lng)).ToList());
        }
        catch (ArgumentException)
        {
            return BadRequest(new { message = "The drawn area isn't a valid shape — try redrawing it." });
        }

        // CreatePolygon builds the ring without checking topology — a self-crossing path (the
        // visitor's drawn shape loops back over itself) constructs without throwing here, and
        // would only surface later as a Postgres/PostGIS error from Within() below instead of a
        // clean 400. A real mouse-drawn freehand shape very commonly has a minor self-intersection
        // like this (a wobble that briefly crosses an earlier segment) despite looking like a
        // perfectly fine shape on screen — the frontend's own point-in-polygon check tolerates
        // that, but GEOS's strict validity rules don't. Buffer(0) is the standard GEOS trick to
        // repair exactly this kind of minor self-intersection (it rebuilds the geometry from its
        // own boundary) before falling back to rejecting it outright — it can turn a self-crossing
        // Polygon into a MultiPolygon (e.g. a bowtie splits into two touching triangles), so this
        // stays typed as the general Geometry base (Within/Intersects both accept any Geometry)
        // rather than the specific Polygon GeoFactory.CreatePolygon returns.
        if (!area.IsValid)
        {
            area = area.Buffer(0);
            if (area.IsEmpty || !area.IsValid)
                return BadRequest(new { message = "The drawn area isn't a valid shape — try redrawing it." });
        }

        var query = _db.Listings
            .AsNoTracking()
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .Include(l => l.Address)
            .Where(l => l.Status == ListingStatus.Active && !l.PriceOnRequest && l.Price > 0)
            .Where(l => l.Location!.Within(area));

        if (dto.PropertyType.HasValue)
            query = query.Where(l => l.PropertyType == dto.PropertyType);

        // Same GIST-indexed Location column as Search's bounding-box filter above — Within()
        // hits it the same way Intersects() does.
        var listings = await query.OrderByDescending(l => l.CreatedAt).Take(500).ToListAsync();

        var isAuthenticated = User.IsAuthenticated();
        // Capped well below the up-to-500 rows the stats are computed from — an agent comparing
        // prices needs the numbers, not 500 photo cards; the newest ones are the most useful
        // reference point (closest to current asking-price behavior in the area).
        const int maxComparables = 24;
        var comparables = listings.Take(maxComparables).Select(l => l.ToDto(isAuthenticated)).ToList();
        await _ownerAgentLookup.AttachOwnerAgentDetailsAsync(comparables);

        return Ok(new CmaResultDto
        {
            Sale = BuildCmaStats(listings.Where(l => l.ListingType == ListingType.Sale)),
            Rent = BuildCmaStats(listings.Where(l => l.ListingType == ListingType.Rent)),
            Comparables = comparables
        });
    }

    private static CmaStatsDto BuildCmaStats(IEnumerable<Listing> matching)
    {
        var list = matching.ToList();
        if (list.Count == 0) return new CmaStatsDto { Count = 0 };

        var pricesPerSqFt = list
            .Where(l => l.AreaSqFt > 0)
            .Select(l => l.Price / l.AreaSqFt)
            .OrderBy(p => p)
            .ToList();

        var now = DateTime.UtcNow;

        return new CmaStatsDto
        {
            Count = list.Count,
            MinPrice = list.Min(l => l.Price),
            MaxPrice = list.Max(l => l.Price),
            AvgPricePerSqFt = pricesPerSqFt.Count > 0 ? pricesPerSqFt.Average() : null,
            MedianPricePerSqFt = pricesPerSqFt.Count > 0 ? MedianOf(pricesPerSqFt) : null,
            AvgDaysOnMarket = list.Average(l => (now - l.CreatedAt).TotalDays)
        };
    }

    // `sorted` must already be ascending — every caller sorts it for its own reasons just before
    // calling this, so re-sorting here would just repeat that work.
    private static decimal MedianOf(List<decimal> sorted)
    {
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 0 ? (sorted[mid - 1] + sorted[mid]) / 2 : sorted[mid];
    }

    // Shared by GetPricePerSqmStats and GetPricePerSqmComparison. AreaSqFt (house/apartment
    // construction area) is 0 on a pure land/commercial listing — those store their area in
    // LotSizeSqm (already m²) instead. Falling back to it here means a land listing's price/m²
    // no longer silently drops out of both admin price-per-sqm features — land is this site's
    // core property type (see the land-flipping-niche zone-analysis pages), so excluding it was
    // excluding most of what an admin would actually want this comparison for.
    private static decimal? EffectiveAreaSqm(int areaSqFt, decimal? lotSizeSqm)
    {
        if (areaSqFt > 0) return areaSqFt * ResidentialAnalysisService.SqmPerSqFt;
        if (lotSizeSqm is { } lot && lot > 0) return lot;
        return null;
    }

    // GET /api/listings/price-per-sqm-stats — admin-only, not surfaced anywhere public. Rolls up
    // price/m² by State/City/Colonia, split by ListingType (Sale vs Rent price/m² are different
    // units — a monthly rent and a sale price can't share one average) AND PropertyType (land's
    // price/m² has nothing in common with a house's, so mixing them into one average would make
    // it meaningless). Grouped in memory rather than via EF's GroupBy-to-SQL: MedianOf needs a
    // materialized, sorted List<decimal> per group, which doesn't translate, and the site's
    // current listing volume (dozens, not thousands) makes pulling every active, priced row into
    // memory once per request cheap.
    [HttpGet("price-per-sqm-stats")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<List<PricePerSqmStatDto>>> GetPricePerSqmStats()
    {
        var rows = await _db.Listings
            .Include(l => l.Address)
            .Where(l => l.Status == ListingStatus.Active && !l.PriceOnRequest && l.Price > 0)
            .Select(l => new
            {
                State = l.Address!.State,
                City = l.Address.City,
                Colonia = l.Address.Colonia,
                l.ListingType,
                l.PropertyType,
                l.Price,
                l.AreaSqFt,
                l.LotSizeSqm
            })
            .ToListAsync();

        var stats = rows
            .Select(r => new { r.State, r.City, r.Colonia, r.ListingType, r.PropertyType, r.Price, Area = EffectiveAreaSqm(r.AreaSqFt, r.LotSizeSqm) })
            .Where(r => r.Area is { } area && area > 0)
            .GroupBy(r => (r.State, r.City, r.Colonia, r.ListingType, r.PropertyType))
            .Select(g =>
            {
                var prices = g.Select(r => r.Price / r.Area!.Value).OrderBy(p => p).ToList();
                return new PricePerSqmStatDto
                {
                    State = g.Key.State,
                    City = g.Key.City,
                    Colonia = g.Key.Colonia,
                    ListingType = g.Key.ListingType.ToString(),
                    PropertyType = g.Key.PropertyType.ToString(),
                    Count = prices.Count,
                    AvgPricePerSqm = Math.Round(prices.Average(), 0),
                    MedianPricePerSqm = Math.Round(MedianOf(prices), 0)
                };
            })
            .OrderBy(s => s.State).ThenBy(s => s.City).ThenBy(s => s.Colonia).ThenBy(s => s.ListingType).ThenBy(s => s.PropertyType)
            .ToList();

        return Ok(stats);
    }

    // GET /api/listings/{id}/price-per-sqm-comparison — admin-only. Compares one listing's own
    // price/m² against comparables of the same ListingType AND PropertyType at four zone levels,
    // narrowest to broadest — mixing property types (e.g. land vs. house) would make the average
    // meaningless, since built property prices per m² dwarf raw land.
    // The listing itself is excluded from every level's stats (l.Id != id), same convention
    // ResidentialAnalysisService.FindComparablesAsync uses to keep a subject from inflating its
    // own comparison. Comparison is against the average, not the median — matches how the
    // adjacent price-per-sqm-stats admin page already frames "the zone" to this same admin.
    [HttpGet("{id:guid}/price-per-sqm-comparison")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ListingPriceComparisonDto>> GetPricePerSqmComparison(Guid id)
    {
        var listing = await _db.Listings.AsNoTracking().Include(l => l.Address).FirstOrDefaultAsync(l => l.Id == id);
        if (listing is null || listing.Address is null) return NotFound();

        var subjectArea = EffectiveAreaSqm(listing.AreaSqFt, listing.LotSizeSqm);
        decimal? subjectPricePerSqm = !listing.PriceOnRequest && listing.Price > 0 && subjectArea is { } sa
            ? listing.Price / sa
            : null;

        var address = listing.Address;
        var comparableListings = _db.Listings
            .Include(l => l.Address)
            .Where(l => l.Id != id
                && l.Status == ListingStatus.Active
                && !l.PriceOnRequest
                && l.Price > 0
                && l.ListingType == listing.ListingType
                && l.PropertyType == listing.PropertyType);

        var zipCode = await BuildZoneComparisonAsync(
            comparableListings.Where(l => l.Address!.ZipCode == address.ZipCode),
            address.ZipCode,
            subjectPricePerSqm);

        var colonia = await BuildZoneComparisonAsync(
            comparableListings.Where(l => l.Address!.State == address.State && l.Address.City == address.City && l.Address.Colonia == address.Colonia),
            address.Colonia,
            subjectPricePerSqm);

        var city = await BuildZoneComparisonAsync(
            comparableListings.Where(l => l.Address!.State == address.State && l.Address.City == address.City),
            address.City,
            subjectPricePerSqm);

        var state = await BuildZoneComparisonAsync(
            comparableListings.Where(l => l.Address!.State == address.State),
            address.State,
            subjectPricePerSqm);

        return Ok(new ListingPriceComparisonDto
        {
            SubjectPricePerSqm = subjectPricePerSqm is { } sp ? Math.Round(sp, 0) : null,
            ZipCode = zipCode,
            Colonia = colonia,
            City = city,
            State = state
        });
    }

    // Shared by GetPricePerSqmComparison's four zone levels — each call's `query` is already
    // filtered down to that one level's comparables, so this only has to price, sort and label
    // them. Pulls raw Price/AreaSqFt/LotSizeSqm rather than a computed price/m² so EffectiveAreaSqm
    // (house-vs-land area) can run in memory, then drops rows with neither area field set.
    private static async Task<ZonePriceComparisonDto> BuildZoneComparisonAsync(IQueryable<Listing> query, string label, decimal? subjectPricePerSqm)
    {
        var rows = await query.Select(l => new { l.Price, l.AreaSqFt, l.LotSizeSqm }).ToListAsync();

        var prices = rows
            .Select(r => EffectiveAreaSqm(r.AreaSqFt, r.LotSizeSqm) is { } area && area > 0 ? r.Price / area : (decimal?)null)
            .Where(p => p is not null)
            .Select(p => p!.Value)
            .ToList();

        if (prices.Count == 0) return new ZonePriceComparisonDto { Label = label, Count = 0 };

        prices.Sort();
        var avg = Math.Round(prices.Average(), 0);

        return new ZonePriceComparisonDto
        {
            Label = label,
            Count = prices.Count,
            AvgPricePerSqm = avg,
            MedianPricePerSqm = Math.Round(MedianOf(prices), 0),
            Comparison = subjectPricePerSqm is { } sp ? (sp > avg ? "above" : sp < avg ? "below" : "equal") : null
        };
    }

    // Same city, listing type, and property type, ranked by how close the price is — a cheap
    // stand-in for a real recommendation engine, matching what the listing detail page's
    // "similar properties" section actually needs.
    [HttpGet("{id:guid}/similar")]
    public async Task<ActionResult<List<ListingDto>>> GetSimilar(Guid id)
    {
        var listing = await _db.Listings.AsNoTracking().Include(l => l.Address).FirstOrDefaultAsync(l => l.Id == id);
        if (listing is null) return NotFound();

        var similar = await _db.Listings
            .AsNoTracking()
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .Include(l => l.Address)
            .Where(l => l.Id != id
                && l.Status == ListingStatus.Active
                && l.ListingType == listing.ListingType
                && l.PropertyType == listing.PropertyType
                && l.Address!.CityLower == listing.Address!.CityLower)
            .OrderBy(l => Math.Abs(l.Price - listing.Price))
            .Take(4)
            .Select(l => l.ToDto(User.IsAuthenticated()))
            .ToListAsync();

        return Ok(similar);
    }
}
