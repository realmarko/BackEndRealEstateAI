using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

// Split out of ListingsController (2026-12-22 maintainability pass): the "Reporte de Viabilidad
// Comercial" / "Reporte de Análisis Residencial" lead-magnet family — preview, gated/ungated PDF,
// and the admin backfill tool. Same "api/listings" route prefix as ListingsController — these are
// still /api/listings/... URLs as far as any caller is concerned, only the C# class handling them
// changed. ListingsController.Create/Update still call ViabilityMatchRecomputer directly (not
// through here) since recomputing matches on publish/edit is part of that CRUD flow, not a report
// endpoint.
[ApiController]
[Route("api/listings")]
public class ListingViabilityReportsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IEmailService _emailService;
    private readonly IViabilityAnalysisService _viabilityAnalysis;
    private readonly IViabilityReportPdfService _viabilityReportPdf;
    private readonly IResidentialAnalysisService _residentialAnalysis;
    private readonly IResidentialAnalysisPdfService _residentialAnalysisPdf;
    private readonly IStaticMapService _staticMap;
    private readonly IMemoryCache _cache;
    private readonly ILogger<ListingViabilityReportsController> _logger;
    // Only used by BackfillViabilityMatches, to keep that work running past the HTTP request's
    // own lifetime (and this controller's own disposal) in a fresh DI scope — see its own comment.
    private readonly IServiceScopeFactory _scopeFactory;

    // Same reasoning/duration as ViabilityPreviewCache.Duration — avoids redoing the
    // comparables/population/appreciation lookups on every repeat page load of the same listing.
    // Not shared with ListingsController (unlike ViabilityPreviewCache) because nothing there
    // needs to invalidate this one: the residential-analysis preview has no "edit a field that
    // feeds it" flow of its own yet.
    private static readonly TimeSpan ResidentialAnalysisCacheDuration = TimeSpan.FromHours(6);

    private static string ResidentialAnalysisCacheKey(Guid listingId) => $"residential-analysis:{listingId}";

    public ListingViabilityReportsController(
        ApplicationDbContext db,
        IEmailService emailService,
        IViabilityAnalysisService viabilityAnalysis,
        IViabilityReportPdfService viabilityReportPdf,
        IResidentialAnalysisService residentialAnalysis,
        IResidentialAnalysisPdfService residentialAnalysisPdf,
        IStaticMapService staticMap,
        IMemoryCache cache,
        ILogger<ListingViabilityReportsController> logger,
        IServiceScopeFactory scopeFactory)
    {
        _db = db;
        _emailService = emailService;
        _viabilityAnalysis = viabilityAnalysis;
        _viabilityReportPdf = viabilityReportPdf;
        _residentialAnalysis = residentialAnalysis;
        _residentialAnalysisPdf = residentialAnalysisPdf;
        _staticMap = staticMap;
        _cache = cache;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    // GET /api/listings/5/viability-preview — every business type's score + why for registered users;
    // anonymous visitors get a ViabilityTeaser, which spends no Places calls. Its own rate limit (see
    // Program.cs's "viability" policy) since this fans out to several DENUE calls per request.
    [EnableRateLimiting("viability")]
    [RejectExpiredToken]
    [HttpGet("{id:guid}/viability-preview")]
    public async Task<ActionResult<ViabilityAnalysisDto>> GetViabilityPreview(Guid id, CancellationToken cancellationToken, [FromQuery] string? giro = null)
    {
        var listing = await _db.Listings.AsNoTracking().Include(l => l.LandUseCategory).FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (listing is null) return NotFound();
        if (!listing.IsCommercialViabilityEligible()) return NotFound();

        var signedIn = User?.Identity?.IsAuthenticated == true;
        if (giro is not null && !signedIn) return Unauthorized();

        // Only catalog keys reach the cache and the analysis.
        if (giro is not null && !await _db.BusinessTypeCriteria.AnyAsync(c => c.Key == giro, cancellationToken))
            return BadRequest(new { message = "giro is not a supported business category." });

        // The page's analysis never asks Google; picking a giro to verify asks about that one only.
        var cacheKey = giro is not null ? ViabilityPreviewCache.GiroKey(id, listing.UpdatedAt, giro)
            : signedIn ? ViabilityPreviewCache.Key(id)
            : ViabilityPreviewCache.AnonymousKey(id, listing.UpdatedAt);
        var places = giro is null ? PlacesScope.None : PlacesScope.Only(giro);
        var analysis = await _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = ViabilityPreviewCache.Duration;
            var lot = ViabilityMatchRecomputer.BuildLotContext(listing) with { Places = places };
            var result = await _viabilityAnalysis.AnalyzeAsync(listing.Latitude, listing.Longitude, lot, cancellationToken);
            // What was just verified must show on the page's own analysis too, not only in this answer.
            if (giro is not null)
            {
                _cache.Remove(ViabilityPreviewCache.Key(id));
                _cache.Remove(ViabilityPreviewCache.AnonymousKey(id, listing.UpdatedAt));
            }
            return signedIn ? result : ViabilityTeaser.Trim(result);
        });

        return Ok(analysis);
    }

    // GET /api/listings/5/viability-report-pdf — same PDF as RequestViabilityReport below, for a
    // registered user, with no name/email form and no Inquiry row.
    [Authorize]
    [EnableRateLimiting("fact-sheet")]
    [HttpGet("{id:guid}/viability-report-pdf")]
    public async Task<IActionResult> GetViabilityReportPdf(Guid id, CancellationToken cancellationToken)
    {
        var listing = await LoadViabilityEligibleListingAsync(id, cancellationToken);
        if (listing is null) return NotFound();

        // isAuthenticated: false keeps the owner's email/phone out of the downloadable file (no lead
        // was captured). useCache: true reuses the entry GetViabilityPreview populates.
        var pdfBytes = await GenerateViabilityReportPdfAsync(listing, isAuthenticated: false, useCache: true, cancellationToken);
        _logger.LogInformation("Viability-report PDF downloaded for listing {ListingId}", id);
        return File(pdfBytes, "application/pdf", $"viabilidad-comercial-{listing.Id}.pdf");
    }

    private async Task<Listing?> LoadViabilityEligibleListingAsync(Guid id, CancellationToken cancellationToken)
    {
        var listing = await _db.Listings
            .AsNoTracking()
            .Include(l => l.Address)
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .Include(l => l.LandUseCategory)
            .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        return listing is not null && listing.IsCommercialViabilityEligible() ? listing : null;
    }

    // Shared by GetViabilityReportPdf (above) and RequestViabilityReport (below) so the
    // cache/map/PDF-generate sequence can't drift out of sync between the two copies. useCache
    // mirrors each endpoint's own pre-existing behavior rather than unifying it: the anonymous GET
    // reuses GetViabilityPreview's cache entry (a free instant follow-up to a page the visitor
    // already loaded), while the gated POST keeps computing a fresh analysis every time, as it
    // always has — changing that would be a real behavior change to an already-shipped, lead-
    // capturing flow, not something this refactor should introduce on its own.
    private async Task<byte[]> GenerateViabilityReportPdfAsync(Listing listing, bool isAuthenticated, bool useCache, CancellationToken cancellationToken)
    {
        var analysis = useCache
            ? await _cache.GetOrCreateAsync(ViabilityPreviewCache.Key(listing.Id), async entry =>
              {
                  entry.AbsoluteExpirationRelativeToNow = ViabilityPreviewCache.Duration;
                  return await _viabilityAnalysis.AnalyzeAsync(listing.Latitude, listing.Longitude, ViabilityMatchRecomputer.BuildLotContext(listing), cancellationToken);
              })
            : await _viabilityAnalysis.AnalyzeAsync(listing.Latitude, listing.Longitude, ViabilityMatchRecomputer.BuildLotContext(listing), cancellationToken);

        var mapImage = await _staticMap.GetStaticMapAsync(listing.Latitude, listing.Longitude, BuildMapMarkers(analysis), cancellationToken);
        return _viabilityReportPdf.Generate(listing.ToDto(isAuthenticated: isAuthenticated), analysis, mapImage);
    }

    // GET /api/listings/5/residential-analysis-preview — the house/apartment counterpart to
    // GetViabilityPreview above: free, ungated, anonymous. Reuses the "viability" rate-limit
    // policy (same cost profile — a handful of DB queries plus an AGEB/Overpass-backed
    // appreciation lookup per request).
    [EnableRateLimiting("viability")]
    [HttpGet("{id:guid}/residential-analysis-preview")]
    public async Task<ActionResult<ResidentialAnalysisDto>> GetResidentialAnalysisPreview(Guid id, CancellationToken cancellationToken)
    {
        var listing = await LoadResidentialEligibleListingAsync(id, cancellationToken);
        if (listing is null) return NotFound();

        var analysis = await _cache.GetOrCreateAsync(ResidentialAnalysisCacheKey(id), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = ResidentialAnalysisCacheDuration;
            return await _residentialAnalysis.AnalyzeAsync(listing, cancellationToken);
        });

        return Ok(analysis);
    }

    // GET /api/listings/5/residential-analysis-pdf — same no-lead-capture pattern as
    // GetViabilityReportPdf above.
    [EnableRateLimiting("fact-sheet")]
    [HttpGet("{id:guid}/residential-analysis-pdf")]
    public async Task<IActionResult> GetResidentialAnalysisPdf(Guid id, CancellationToken cancellationToken)
    {
        var listing = await LoadResidentialEligibleListingAsync(id, cancellationToken);
        if (listing is null) return NotFound();

        var analysis = await _cache.GetOrCreateAsync(ResidentialAnalysisCacheKey(id), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = ResidentialAnalysisCacheDuration;
            return await _residentialAnalysis.AnalyzeAsync(listing, cancellationToken);
        });

        var pdfBytes = _residentialAnalysisPdf.Generate(listing.ToDto(isAuthenticated: false), analysis);
        _logger.LogInformation("Anonymous residential-analysis PDF downloaded for listing {ListingId}", id);
        return File(pdfBytes, "application/pdf", $"analisis-residencial-{listing.Id}.pdf");
    }

    private async Task<Listing?> LoadResidentialEligibleListingAsync(Guid id, CancellationToken cancellationToken)
    {
        var listing = await _db.Listings
            .AsNoTracking()
            .Include(l => l.Address)
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        return listing is not null && listing.IsResidentialAnalysisEligible() ? listing : null;
    }

    // One listing's worth of the backfill below, so an admin who changed a giro or the listing's
    // data doesn't have to pay for recomputing every property. An ineligible listing just loses
    // its stored matches.
    [Authorize(Roles = "Admin")]
    [HttpPost("{id:guid}/viability-recompute")]
    public async Task<IActionResult> RecomputeViability(Guid id, CancellationToken cancellationToken)
    {
        var listing = await _db.Listings.AsNoTracking().Include(l => l.LandUseCategory).FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (listing is null) return NotFound();

        _cache.Remove(ViabilityPreviewCache.Key(id));
        return await ViabilityMatchRecomputer.RecomputeAsync(_db, _viabilityAnalysis, _logger, listing, cancellationToken)
            ? NoContent()
            : StatusCode(StatusCodes.Status502BadGateway, new { message = "No se pudo recalcular la viabilidad." });
    }

    // One-time (or rerun-as-needed) backfill for listings published before this feature shipped —
    // ViabilityMatchRecomputer.RecomputeAsync only ever runs from ListingsController's Create/
    // Update, so anything already live has zero stored matches until it's next edited. Admin-only
    // operational tool, not part of the regular owner publish/edit flow.
    //
    // Fires the actual work in the background (IServiceScopeFactory, not this request's own _db)
    // and returns immediately — confirmed live that running it inline instead blocks the response
    // long enough (dozens of listings × several external API calls each) for CloudFront's own
    // timeout to kill the connection partway through, which leaves an admin with no way to tell
    // whether it actually finished, and silently stops the loop for whatever listings hadn't been
    // reached yet. A background Task survives that disconnect; this controller instance (and its
    // request-scoped _db) does not, which is exactly why it needs its own scope instead.
    [Authorize(Roles = "Admin")]
    [HttpPost("backfill-viability-matches")]
    public async Task<IActionResult> BackfillViabilityMatches(
        [FromServices] IOptions<GoogleMapsOptions> googleMaps,
        [FromQuery] bool confirm = false)
    {
        var listingIds = await _db.Listings
            .Where(l => l.Status == ListingStatus.Active
                && Listing.ViabilityEligiblePropertyTypes.Contains(l.PropertyType)
                && (!Listing.CommercialViabilityHousePropertyTypes.Contains(l.PropertyType)
                    || (l.LotSizeSqm >= Listing.MinHouseLotSizeSqm
                        && !EF.Functions.ILike(l.Title, "%fraccionamiento%") && !EF.Functions.ILike(l.Description, "%fraccionamiento%"))))
            .Select(l => l.Id)
            .ToListAsync();

        // Before anything with side effects, the stale-row purge below included.
        if (!confirm)
            return Conflict(RecomputeEstimate.For(listingIds.Count, 0,
                googleMaps.Value.PlacesApiEnabled, "propiedades"));

        // The query above only ever recomputes eligible listings — a listing that just became
        // ineligible (e.g. a house edited to mention "fraccionamiento", or no longer Active) is
        // silently skipped, leaving its old ListingViabilityMatch rows in place forever unless
        // it happens to be edited again. Purge those stale rows for every *in*eligible listing
        // up front, synchronously (pure DB delete, no external calls, so no need to run it in the
        // background like the recompute below).
        await _db.ListingViabilityMatches
            .Where(m => _db.Listings.Any(l => l.Id == m.ListingId
                && (l.Status != ListingStatus.Active
                    || !Listing.ViabilityEligiblePropertyTypes.Contains(l.PropertyType)
                    || (Listing.CommercialViabilityHousePropertyTypes.Contains(l.PropertyType)
                        && (l.LotSizeSqm == null || l.LotSizeSqm < Listing.MinHouseLotSizeSqm
                            || EF.Functions.ILike(l.Title, "%fraccionamiento%") || EF.Functions.ILike(l.Description, "%fraccionamiento%"))))))
            .ExecuteDeleteAsync();

        _ = Task.Run(async () =>
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var viabilityAnalysis = scope.ServiceProvider.GetRequiredService<IViabilityAnalysisService>();
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<ListingViabilityReportsController>>();

            foreach (var id in listingIds)
            {
                var listing = await db.Listings.AsNoTracking().Include(l => l.LandUseCategory).FirstOrDefaultAsync(l => l.Id == id);
                if (listing is null) continue;
                await ViabilityMatchRecomputer.RecomputeAsync(db, viabilityAnalysis, logger, listing, CancellationToken.None);
            }

            logger.LogInformation("Viability-match backfill finished: {Count} listings processed", listingIds.Count);
        });

        return Accepted(new { message = "Backfill started in the background — check the logs for completion.", count = listingIds.Count });
    }

    // Mirrors the interactive viability-report page's own marker color scheme
    // (viability-report-page.component.ts's CATEGORY_ICONS), keyed by PoiCategoryResultDto.Key
    // (stable, unlike DisplayName) so the PDF's static map and the live page read as the same
    // product, not two different visualizations of the same data.
    private static readonly Dictionary<string, string> PoiCategoryMarkerColors = new()
    {
        ["escuela"] = "blue",
        ["centroComercial"] = "purple",
        ["hospital"] = "red",
        ["gasolinera"] = "yellow"
    };
    private const string TransitMarkerColor = "green";

    private static List<StaticMapMarker> BuildMapMarkers(ViabilityAnalysisDto analysis)
    {
        var markers = new List<StaticMapMarker>();
        foreach (var categoria in analysis.PoiProximity)
        {
            var color = PoiCategoryMarkerColors.GetValueOrDefault(categoria.Key, "gray");
            foreach (var ejemplo in categoria.Ejemplos)
            {
                markers.Add(new StaticMapMarker(ejemplo.Lat, ejemplo.Lng, color));
            }
        }
        foreach (var stop in analysis.NearbyTransit)
        {
            markers.Add(new StaticMapMarker(stop.Lat, stop.Lng, TransitMarkerColor));
        }
        foreach (var road in analysis.NearbyRoads)
        {
            markers.Add(new StaticMapMarker(road.Lat, road.Lng, "orange"));
        }
        return markers;
    }

    // POST /api/listings/5/viability-report — the gated half: captures the lead (same "answer a
    // few questions, get the PDF" shape as InquiriesController.Create, but anonymous — a lead
    // magnet has to work for a visitor with no account), emails the full report, AND hands the
    // same PDF back in the response body so the page can also offer an immediate download —
    // the lead is already captured either way, so there's no reason to make them wait on an
    // email just to see the document they were promised. Also leaves an Inquiry row (SenderId
    // null — there's no account) so the listing owner sees "someone requested a viability
    // report" in their own Inquiries inbox, same as any other lead.
    [Authorize]
    [EnableRateLimiting("fact-sheet")]
    [HttpPost("{id:guid}/viability-report")]
    public async Task<IActionResult> RequestViabilityReport(Guid id, ViabilityReportRequestDto dto, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dto.Name) || string.IsNullOrWhiteSpace(dto.Email))
            return BadRequest(new { message = "Name and email are required." });

        var listing = await LoadViabilityEligibleListingAsync(id, cancellationToken);
        if (listing is null) return NotFound();

        _db.Inquiries.Add(new Inquiry
        {
            ListingId = listing.Id,
            SenderId = null,
            SenderName = dto.Name,
            SenderEmail = dto.Email,
            SenderPhone = dto.Phone,
            Message = "Solicitó el Reporte de Viabilidad Comercial de este terreno."
        });
        await _db.SaveChangesAsync(cancellationToken);

        var pdfBytes = await GenerateViabilityReportPdfAsync(listing, isAuthenticated: true, useCache: false, cancellationToken);

        // Best-effort, same reasoning as SendFactSheetPdfAsync: the lead is already captured
        // (the Inquiry above) and the PDF is returned to the caller regardless, so a failure
        // sending the email must never turn into an error response for this request.
        await SendViabilityReportPdfAsync(dto.Email, dto.Name, listing, pdfBytes);

        return File(pdfBytes, "application/pdf", $"viabilidad-comercial-{listing.Id}.pdf");
    }

    private async Task SendViabilityReportPdfAsync(string toEmail, string toName, Listing listing, byte[] pdfBytes)
    {
        try
        {
            var subject = $"Reporte de Viabilidad Comercial: {listing.Title}";
            var body =
                "Gracias por tu interés en este predio:\n\n" +
                $"{listing.Title}\n{listing.Address!.ToEmailLine()}\n\n" +
                "Adjuntamos el reporte de viabilidad comercial en PDF: qué tan apto es este terreno para distintos giros de negocio y por qué.";
            var fileName = $"viabilidad-comercial-{listing.Id}.pdf";
            await _emailService.SendAsync(toEmail, toName, subject, body, new EmailAttachment(pdfBytes, fileName, "application/pdf"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send viability-report email to {Email} for listing {ListingId}", toEmail, listing.Id);
        }
    }
}
