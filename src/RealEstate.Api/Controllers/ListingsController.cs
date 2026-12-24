using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

[ApiController]
[Route("api/listings")]
public class ListingsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    // Agent lives in RealEstateDbContext; Listing lives in ApplicationDbContext (it's really
    // just the Identity DbContext, reused for listings) — same split as AgentsController.
    // There's no EF-enforced FK between a listing's owner and an agent, so OwnerCompany is
    // attached after the fact by matching OwnerId to Agent.UserId (see
    // OwnerAgentAttachmentExtensions.AttachOwnerAgentDetailsAsync).
    private readonly RealEstateDbContext _agentsDb;
    private readonly IPhotoUploadService _photoUploadService;
    private readonly IEmailService _emailService;
    private readonly IOwnerAgentLookupService _ownerAgentLookup;
    private readonly IFactSheetBuilderService _factSheetBuilder;
    // Still needed here (not just by ListingViabilityReportsController): Create/Update call
    // ViabilityMatchRecomputer.RecomputeAsync directly as part of publishing/editing a listing.
    private readonly IViabilityAnalysisService _viabilityAnalysis;
    private readonly IListingDraftParsingService _listingDraftParsing;
    private readonly IListingDescriptionGenerationService _listingDescriptionGeneration;
    private readonly IMapSearchParsingService _mapSearchParsing;
    private readonly IGoogleMapsLinkResolverService _mapsLinkResolver;
    private readonly IProdSyncService _prodSync;
    private readonly ProdSyncOptions _prodSyncOptions;
    private readonly UserManager<ApplicationUser> _userManager;
    // Still needed here: Update/UpdateLocation invalidate the cached viability-preview analysis
    // (see ViabilityPreviewCache) when an edit changes a field that analysis depends on.
    private readonly IMemoryCache _cache;
    private readonly ILogger<ListingsController> _logger;

    public ListingsController(
        ApplicationDbContext db,
        RealEstateDbContext agentsDb,
        IPhotoUploadService photoUploadService,
        IEmailService emailService,
        IOwnerAgentLookupService ownerAgentLookup,
        IFactSheetBuilderService factSheetBuilder,
        IViabilityAnalysisService viabilityAnalysis,
        IListingDraftParsingService listingDraftParsing,
        IListingDescriptionGenerationService listingDescriptionGeneration,
        IMapSearchParsingService mapSearchParsing,
        IGoogleMapsLinkResolverService mapsLinkResolver,
        IProdSyncService prodSync,
        IOptions<ProdSyncOptions> prodSyncOptions,
        UserManager<ApplicationUser> userManager,
        IMemoryCache cache,
        ILogger<ListingsController> logger)
    {
        _db = db;
        _agentsDb = agentsDb;
        _photoUploadService = photoUploadService;
        _emailService = emailService;
        _ownerAgentLookup = ownerAgentLookup;
        _factSheetBuilder = factSheetBuilder;
        _viabilityAnalysis = viabilityAnalysis;
        _listingDraftParsing = listingDraftParsing;
        _listingDescriptionGeneration = listingDescriptionGeneration;
        _mapSearchParsing = mapSearchParsing;
        _mapsLinkResolver = mapsLinkResolver;
        _prodSync = prodSync;
        _prodSyncOptions = prodSyncOptions.Value;
        _userManager = userManager;
        _cache = cache;
        _logger = logger;
    }

    // GET /api/listings?city=Austin&listingType=Sale&minPrice=100000&...
    [HttpGet]
    public async Task<ActionResult<PagedResult<ListingDto>>> Search([FromQuery] ListingSearchQuery q)
    {
        var isAuthenticated = User.IsAuthenticated();
        var query = _db.Listings
            // Read-only: this result is never saved back, so there's no reason to pay for change
            // tracking on every row of the app's highest-traffic endpoint.
            .AsNoTracking()
            // Two collection navigations (Images, ViabilityMatches) in the same Include chain is
            // EF's classic cartesian-explosion trap: without AsSplitQuery, a single SQL query JOINs
            // both, so one page of listings comes back as #listings × #images × #viabilityMatches
            // rows — a 20-row page with 5 photos and 3 matches each ships ~300 rows instead of 20.
            // AsSplitQuery issues one query per collection instead, each unmultiplied.
            .AsSplitQuery()
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .Include(l => l.Address)
            .Include(l => l.ViabilityMatches)
            // Active only: a Removed listing is soft-deleted, and a SoldOrRented one has its own
            // "Marcar como vendida/rentada" flow (UpdateStatus below) specifically so it drops out
            // of public search/map results — only the owner's own "mine" list still shows it.
            .Where(l => l.Status == ListingStatus.Active)
            .AsQueryable();

        query = query.ApplyFilters(q);

        if (!string.IsNullOrWhiteSpace(q.Company))
        {
            // Same "primary brokerage, else oldest" rule as Agent.Company, which is what each
            // listing's OwnerCompany shows.
            var company = q.Company.Trim().ToLower();
            var ownerIds = await _agentsDb.Agents
                .Where(a => a.UserId != null && a.AgentBrokerages
                    .OrderByDescending(ab => ab.IsPrimary)
                    .ThenBy(ab => ab.JoinedAt)
                    .Select(ab => ab.Brokerage!.Name.ToLower())
                    .FirstOrDefault()!
                    .Contains(company))
                .Select(a => a.UserId!.Value)
                .ToListAsync();
            query = query.Where(l => ownerIds.Contains(l.OwnerId));
        }

        // Google Maps viewport bounding box filter (pan/zoom search)
        if (q.SwLat.HasValue && q.SwLng.HasValue && q.NeLat.HasValue && q.NeLng.HasValue)
        {
            // .NET's query-string double binder accepts NaN/Infinity/out-of-range values as
            // "valid" doubles — without this, a malformed corner silently returns zero results
            // (or every row, if the comparisons happen to invert) instead of a clear 400.
            if (!GeoValidation.IsValidLat(q.SwLat.Value))
                return BadRequest(new { message = "swLat must be a finite number between -90 and 90." });
            if (!GeoValidation.IsValidLat(q.NeLat.Value))
                return BadRequest(new { message = "neLat must be a finite number between -90 and 90." });
            if (!GeoValidation.IsValidLng(q.SwLng.Value))
                return BadRequest(new { message = "swLng must be a finite number between -180 and 180." });
            if (!GeoValidation.IsValidLng(q.NeLng.Value))
                return BadRequest(new { message = "neLng must be a finite number between -180 and 180." });
            if (q.SwLat.Value >= q.NeLat.Value)
                return BadRequest(new { message = "swLat must be less than neLat." });
            if (q.SwLng.Value >= q.NeLng.Value)
                return BadRequest(new { message = "swLng must be less than neLng." });

            // Uses the GIST-indexed Location column (see Listing.cs), not a direct lat/lng range
            // comparison — a plain B-tree on (Latitude, Longitude) can't efficiently satisfy a
            // true 2D range query, same reasoning as GeomarketingController's AGEB bbox search.
            var bbox = GeoFactory.CreateBoundingBox(q.SwLat.Value, q.SwLng.Value, q.NeLat.Value, q.NeLng.Value);
            query = query.Where(l => l.Location!.Intersects(bbox));
        }

        var totalCount = await query.CountAsync();

        var page = Math.Max(q.Page, 1);
        var pageSize = Math.Clamp(q.PageSize, 1, 100);

        var items = await query
            .OrderByDescending(l => l.CreatedAt)
            // Tie-breaker: without it, rows sharing a CreatedAt can repeat or vanish across pages.
            .ThenBy(l => l.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => l.ToDto(isAuthenticated))
            .ToListAsync();

        await _ownerAgentLookup.AttachOwnerAgentDetailsAsync(items);

        return Ok(new PagedResult<ListingDto>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        });
    }

    // POST /api/listings/{id}/send-to-prod — "Enviar a producción" admin button on the listing
    // detail page. Admin-only, and only does anything where ProdSync:TargetApiUrl is configured
    // (dev only — see ProdSyncOptions). Create-only by design: alreadyExists=true means nothing
    // was touched, on this or any previous call for the same listing.
    [HttpPost("{id:guid}/send-to-prod")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SendToProd(Guid id)
    {
        var result = await _prodSync.SendToProdAsync(id);
        if (result.AlreadyExists) return Ok(new { alreadyExists = true });
        if (!result.Success) return BadRequest(new { message = result.ErrorMessage ?? "No se pudo enviar a producción." });
        return Ok(new { alreadyExists = false });
    }

    // Shared by the two prod-sync endpoints below. No [Authorize]: dev and prod are separate
    // Identity databases, so a dev admin's JWT proves nothing here — ProdSyncOptions.SharedSecret
    // (identical in both environments' user-secrets) stands in for auth instead. Also refuses the
    // placeholder value so an environment that never configured a real secret can't be synced
    // into by guessing/omitting the header.
    private bool HasValidProdSyncSecret()
    {
        var configured = _prodSyncOptions.SharedSecret;
        if (string.IsNullOrWhiteSpace(configured) || configured.StartsWith("CHANGE_ME", StringComparison.Ordinal)) return false;
        return Request.Headers.TryGetValue("X-Prod-Sync-Secret", out var provided) && provided == configured;
    }

    // GET /api/listings/prod-sync/{id}/exists — lets ProdSyncService (running on dev) check
    // before transferring any photos whether this listing was already sent.
    [HttpGet("prod-sync/{id:guid}/exists")]
    public async Task<ActionResult<ProdSyncExistsDto>> ProdSyncExists(Guid id)
    {
        if (!HasValidProdSyncSecret()) return Unauthorized();
        var exists = await _db.Listings.AnyAsync(l => l.Id == id);
        return Ok(new ProdSyncExistsDto { Exists = exists });
    }

    // POST /api/listings/prod-sync/import — receiving half of "Enviar a producción". Create-only:
    // a listing with this Id already present means a previous (or concurrent) call already
    // imported it, so this returns 409 and changes nothing, rather than overwriting whatever is
    // already live — the admin explicitly wants a one-way, one-time copy, never an overwrite of
    // edits made directly in this environment afterwards.
    [HttpPost("prod-sync/import")]
    public async Task<ActionResult<ListingDto>> ProdSyncImport([FromForm] ProdSyncImportDto dto)
    {
        if (!HasValidProdSyncSecret()) return Unauthorized();

        if (!dto.PriceOnRequest && dto.Price <= 0)
        {
            return BadRequest(new { message = "Price must be greater than 0, or mark the listing as price-on-request." });
        }

        if (await _db.Listings.AnyAsync(l => l.Id == dto.Id))
        {
            return Conflict(new { message = "This listing already exists in this environment; prod-sync import is create-only." });
        }

        var owner = string.IsNullOrWhiteSpace(dto.OwnerEmail) ? null : await _userManager.FindByEmailAsync(dto.OwnerEmail);
        if (owner is null)
        {
            // No matching account here (common: a dev-only test owner/agent) — assign to this
            // environment's own Admin instead of refusing outright or fabricating a new account
            // for someone who never asked for one here.
            var admins = await _userManager.GetUsersInRoleAsync("Admin");
            owner = admins.FirstOrDefault();
            if (owner is null)
            {
                return StatusCode(500, new { message = "No Admin account exists in this environment to assign ownership to." });
            }
        }

        var (imageUrls, uploadError) = await BuildImageUrlsAsync(dto.ExistingImageUrls, dto.Photos, $"listings/{dto.Id}");
        if (uploadError is not null) return uploadError;

        var listing = new Listing
        {
            Id = dto.Id,
            OwnerId = owner.Id,
            Title = dto.Title,
            Description = dto.Description,
            ListingType = dto.ListingType,
            PropertyType = dto.PropertyType,
            Status = dto.Status,
            Price = dto.Price,
            PriceOnRequest = dto.PriceOnRequest,
            Currency = dto.Currency,
            Address = new ListingAddress
            {
                Street = dto.Street,
                Colonia = dto.Colonia ?? string.Empty,
                City = dto.City,
                State = dto.State,
                ZipCode = dto.ZipCode ?? string.Empty,
                Country = dto.Country
            },
            Latitude = dto.Latitude,
            Longitude = dto.Longitude,
            Bedrooms = dto.Bedrooms,
            Bathrooms = dto.Bathrooms,
            AreaSqFt = dto.AreaSqFt,
            YearBuilt = dto.YearBuilt,
            ParkingSpaces = dto.ParkingSpaces,
            ParkingIsCovered = dto.ParkingIsCovered,
            Floors = dto.Floors,
            LotSizeSqm = dto.LotSizeSqm,
            GardenSizeSqm = dto.GardenSizeSqm,
            HasHeatingCooling = dto.HasHeatingCooling,
            HasRoofGarden = dto.HasRoofGarden,
            HoaFee = dto.HoaFee,
            VideoTourUrl = dto.VideoTourUrl,
            ConstructionCondition = dto.ConstructionCondition,
            FacadeOrientation = dto.FacadeOrientation,
            HasNaturalGas = dto.HasNaturalGas,
            HasLpGas = dto.HasLpGas,
            HasCistern = dto.HasCistern,
            CisternCapacityLiters = dto.CisternCapacityLiters,
            HasWell = dto.HasWell,
            HasKitchen = dto.HasKitchen,
            HasLivingRoom = dto.HasLivingRoom,
            HasDiningRoom = dto.HasDiningRoom,
            HasPool = dto.HasPool,
            HasTerrace = dto.HasTerrace,
            HasBalcony = dto.HasBalcony,
            HasServiceRoom = dto.HasServiceRoom,
            HasLaundryArea = dto.HasLaundryArea,
            HasStorageRoom = dto.HasStorageRoom,
            HasGym = dto.HasGym,
            HasSecurity = dto.HasSecurity,
            HasElevator = dto.HasElevator,
            HasBbqArea = dto.HasBbqArea,
            LandUseZoning = dto.LandUseZoning,
            LandUseCategoryId = dto.LandUseCategoryId,
            LandTenure = dto.LandTenure,
            HasEjidalCertificate = dto.HasEjidalCertificate,
            CosCoefficient = dto.CosCoefficient,
            CusCoefficient = dto.CusCoefficient,
            MaxHeightMeters = dto.MaxHeightMeters,
            IsFreeOfLiens = dto.IsFreeOfLiens,
            HasPropertyTaxDebt = dto.HasPropertyTaxDebt,
            HasWaterDebt = dto.HasWaterDebt,
            AcceptsCashPayment = dto.AcceptsCashPayment,
            AcceptsBankFinancing = dto.AcceptsBankFinancing,
            AcceptsInfonavitFovissste = dto.AcceptsInfonavitFovissste,
            FrontageWidthMeters = dto.FrontageWidthMeters,
            FrontageDepthMeters = dto.FrontageDepthMeters,
            CommercialUnitCount = dto.CommercialUnitCount,
            HasApartmentUnit = dto.HasApartmentUnit,
            HasPotableWater = dto.HasPotableWater,
            HasDrainage = dto.HasDrainage,
            HasElectricity = dto.HasElectricity,
            HasThreePhaseElectricity = dto.HasThreePhaseElectricity,
            HasTelecomService = dto.HasTelecomService,
            HasVehicleAccess = dto.HasVehicleAccess,
            HasPavedStreet = dto.HasPavedStreet,
            IsDeadEndStreet = dto.IsDeadEndStreet,
            AccessPointLatitude = dto.AccessPointLatitude,
            AccessPointLongitude = dto.AccessPointLongitude,
            HasNearbyUTurn = dto.HasNearbyUTurn,
            IsCornerLot = dto.IsCornerLot,
            StreetFrontageCount = dto.StreetFrontageCount,
            PrimaryVialidadType = dto.PrimaryVialidadType,
            LotShape = dto.LotShape,
            Topography = dto.Topography,
            IsFloodRiskZone = dto.IsFloodRiskZone,
            CadastralValue = dto.CadastralValue,
            Images = imageUrls.Select((url, idx) => new ListingImage
            {
                Url = url,
                IsPrimary = idx == 0,
                SortOrder = idx
            }).ToList()
        };

        listing.PriceHistory.Add(new ListingPriceHistory
        {
            ListingId = listing.Id,
            Price = listing.Price,
            Currency = listing.Currency,
            RecordedAt = listing.CreatedAt
        });

        _db.Listings.Add(listing);
        await _db.SaveChangesAsync();

        var created = await _db.Listings
            .Include(l => l.Images).Include(l => l.Owner).Include(l => l.Address)
            .FirstAsync(l => l.Id == listing.Id);

        return Ok(created.ToDto(isAuthenticated: true));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ListingDto>> GetById(Guid id)
    {
        var listing = await _db.Listings
            .AsNoTracking()
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .Include(l => l.Address)
            .FirstOrDefaultAsync(l => l.Id == id);

        if (listing is null) return NotFound();

        var dto = listing.ToDto(User.IsAuthenticated());
        // The detail page shows one contact email to anonymous visitors too: the owner's contact
        // when the agent card is hidden, the listing account's otherwise. Only that one, and only
        // here: list endpoints keep redacting, so emails can't be harvested a page at a time.
        if (listing.HideAgentContact) dto.OwnerContactEmail = listing.OwnerContactEmail;
        else dto.OwnerEmail = listing.Owner?.Email ?? string.Empty;
        await _ownerAgentLookup.AttachOwnerAgentDetailsAsync([dto]);
        return Ok(dto);
    }

    // Fire-and-forget from the detail page on load (see listing-detail.component.ts) — the
    // frontend debounces repeat calls per browser via localStorage, so this isn't deduplicated
    // again here. A no-op 404 for a since-deleted listing is fine; the caller doesn't act on the
    // response either way.
    [EnableRateLimiting("view-count")]
    [HttpPost("{id:guid}/view")]
    public async Task<IActionResult> RecordView(Guid id)
    {
        var rows = await _db.Listings
            .Where(l => l.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.ViewCount, l => l.ViewCount + 1));

        return rows == 0 ? NotFound() : NoContent();
    }

    // Anonymous, direct PDF download — the target of the "fact sheet" QR code shown on the
    // listing detail page: scanning it from a printed sign or flyer should hand over the fact
    // sheet immediately, with no login and no detour through the site itself. Rate-limited (see
    // Program.cs's "fact-sheet" policy) since, unlike a plain GET, this renders a PDF and
    // downloads several S3 photos per call — real cost an anonymous caller could otherwise
    // trigger on a loop against one known listing id.
    [EnableRateLimiting("fact-sheet")]
    [HttpGet("{id:guid}/fact-sheet.pdf")]
    public async Task<IActionResult> GetFactSheetPdf(Guid id)
    {
        var listing = await _db.Listings
            .AsNoTracking()
            .Include(l => l.Address)
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (listing is null) return NotFound();

        var pdfBytes = await _factSheetBuilder.BuildAsync(listing);
        return File(pdfBytes, "application/pdf", $"ficha-tecnica-{listing.Id}.pdf");
    }

    // GET /api/listings/5/price-history — oldest first, so the frontend can render it as a
    // timeline (or compute deltas between consecutive entries) without re-sorting.
    [HttpGet("{id:guid}/price-history")]
    public async Task<ActionResult<List<ListingPriceHistoryDto>>> GetPriceHistory(Guid id)
    {
        var listingExists = await _db.Listings.AnyAsync(l => l.Id == id);
        if (!listingExists) return NotFound();

        var history = await _db.ListingPriceHistories
            .Where(h => h.ListingId == id)
            .OrderBy(h => h.RecordedAt)
            .Select(h => new ListingPriceHistoryDto
            {
                Price = h.Price,
                Currency = h.Currency,
                RecordedAt = h.RecordedAt
            })
            .ToListAsync();

        return Ok(history);
    }

    // Listings owned by the current user (for the "My Listings" dashboard)
    [Authorize(Roles = "Owner")]
    [HttpGet("mine")]
    public async Task<ActionResult<List<ListingDto>>> Mine()
    {
        var userId = User.GetUserId();
        var listings = await _db.Listings
            .AsNoTracking()
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .Include(l => l.Address)
            .Where(l => l.OwnerId == userId)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync();

        return Ok(listings.Select(l => l.ToDto(isAuthenticated: true)));
    }

    // Owners (including Agents, who are also Owners) may publish at most this many listings
    // per calendar month.
    private const int MaxListingsPerMonth = 15;

    // Shared by MyQuota() and Create() so the two never drift apart on how "this month" or
    // "used" is defined. Removed (soft-deleted) listings don't count — an owner who deletes a
    // mistake should get that slot back the same month, not have it stuck against them until
    // the month rolls over.
    private async Task<(int Used, DateTime StartOfMonth)> GetListingsUsedThisMonthAsync(Guid userId)
    {
        var startOfMonth = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var used = await _db.Listings.CountAsync(l =>
            l.OwnerId == userId && l.CreatedAt >= startOfMonth && l.Status != ListingStatus.Removed);
        return (used, startOfMonth);
    }

    [Authorize(Roles = "Owner")]
    [HttpGet("mine/quota")]
    public async Task<ActionResult<ListingQuotaDto>> MyQuota()
    {
        var (used, startOfMonth) = await GetListingsUsedThisMonthAsync(User.GetUserId());

        // Admins aren't subject to the monthly cap (see Create below) — report it as unlimited
        // rather than a count against a limit that will never actually block them.
        if (User.IsInRole("Admin"))
        {
            return Ok(new ListingQuotaDto
            {
                Limit = int.MaxValue,
                Used = used,
                Remaining = int.MaxValue,
                ResetsAt = startOfMonth.AddMonths(1)
            });
        }

        return Ok(new ListingQuotaDto
        {
            Limit = MaxListingsPerMonth,
            Used = used,
            Remaining = Math.Max(0, MaxListingsPerMonth - used),
            ResetsAt = startOfMonth.AddMonths(1)
        });
    }

    // Best-effort autofill for /listings/new: extracts structured fields from a pasted
    // classified-ad text (Claude Haiku, see ListingDraftParsingService) so the owner starts from
    // a pre-filled form instead of a blank one. Never creates or touches a listing itself — the
    // owner still reviews every field and clicks the normal Create button, same as always.
    [Authorize(Roles = "Owner")]
    [EnableRateLimiting("listing-draft-parse")]
    [HttpPost("parse-draft")]
    public async Task<ActionResult<ListingDraftParseResultDto>> ParseDraft(ListingDraftParseRequestDto dto, CancellationToken cancellationToken)
    {
        // Kicked off alongside the AI call, not after it — independent work (one's an Anthropic
        // call, the other's an HTTP redirect-follow + Geocoding API call), so there's no reason
        // to pay their latency serially. TryResolveAsync never throws (see its own doc comment),
        // so awaiting it can't turn a successful text parse into an unrelated 502.
        var mapsResolutionTask = _mapsLinkResolver.TryResolveAsync(dto.Text, cancellationToken);
        try
        {
            var result = await _listingDraftParsing.ParseAsync(dto.Text, cancellationToken);
            var mapsResolution = await mapsResolutionTask;
            result.Lat = mapsResolution.Coordinates?.Lat;
            result.Lng = mapsResolution.Coordinates?.Lng;
            result.MapsLinkResolutionFailed = mapsResolution is { LinkFound: true, Coordinates: null };
            return Ok(result);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Listing draft parsing failed");
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "No pudimos autocompletar el formulario en este momento. Llena los campos manualmente." });
        }
    }

    // The mirror image of ParseDraft above: drafts a description from whatever structured fields
    // the owner has already filled in (ListingDescriptionGenerationService), for a "Generar con
    // IA" button next to the description field. Never saves anything — the owner still reviews
    // and can edit the result before clicking the normal Create/Update button, same pattern as
    // every AI-assisted field in this form.
    [Authorize(Roles = "Owner")]
    [EnableRateLimiting("listing-draft-parse")]
    [HttpPost("generate-description")]
    public async Task<ActionResult<GenerateListingDescriptionResultDto>> GenerateDescription(GenerateListingDescriptionRequestDto dto, CancellationToken cancellationToken)
    {
        try
        {
            var description = await _listingDescriptionGeneration.GenerateAsync(dto, cancellationToken);
            return Ok(new GenerateListingDescriptionResultDto { Description = description });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Listing description generation failed");
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "No pudimos generar una descripción en este momento. Escríbela manualmente." });
        }
    }

    // Natural-language search box on /map (MapSearchParsingService): turns a free-text query like
    // "casas en venta en Cholula bajo 3 millones" into the map's existing structured filters.
    // Public/anonymous on purpose — unlike ParseDraft/GenerateDescription above, this is used by
    // anyone browsing the public map, not just a logged-in Owner — see the "map-search-parse"
    // rate-limit policy's own comment for why its budget is tighter. Never touches listing data
    // itself, same "the frontend applies the result as normal filters, nothing is saved" shape.
    [AllowAnonymous]
    [EnableRateLimiting("map-search-parse")]
    [HttpPost("parse-map-search")]
    public async Task<ActionResult<MapSearchParseResultDto>> ParseMapSearch(MapSearchParseRequestDto dto, CancellationToken cancellationToken)
    {
        var query = dto.Query?.Trim();
        if (string.IsNullOrEmpty(query))
        {
            return Ok(new MapSearchParseResultDto());
        }

        // Defensive clamp in case a caller bypasses the frontend's own maxlength — bounds the
        // Anthropic request size regardless, same reasoning as every other free-text AI input here.
        if (query.Length > 300)
        {
            query = query[..300];
        }

        try
        {
            var result = await _mapSearchParsing.ParseAsync(query, cancellationToken);
            return Ok(result);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Map search parsing failed");
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "No pudimos interpretar esa búsqueda en este momento. Usa los filtros manuales." });
        }
    }

    [Authorize(Roles = "Owner")]
    [HttpPost]
    public async Task<ActionResult<ListingDto>> Create([FromForm] ListingCreateDto dto, CancellationToken cancellationToken)
    {
        if (!dto.PriceOnRequest && dto.Price <= 0)
        {
            return BadRequest(new { message = "Price must be greater than 0, or mark the listing as price-on-request." });
        }

        var userId = User.GetUserId();
        if (!User.IsInRole("Admin"))
        {
            var (listingsThisMonth, _) = await GetListingsUsedThisMonthAsync(userId);
            if (listingsThisMonth >= MaxListingsPerMonth)
            {
                return BadRequest(new { message = $"You've reached the limit of {MaxListingsPerMonth} listings per month. Try again next month." });
            }
        }

        if (dto.BrokerageId.HasValue && !await _agentsDb.Agents.AnyAsync(a => a.UserId == userId && a.AgentBrokerages.Any(ab => ab.BrokerageId == dto.BrokerageId)))
            return BadRequest(new { message = "You can only publish a listing under a brokerage you belong to." });

        // Generated up front so newly uploaded photos can be namespaced under this listing's
        // own id in S3 from the very first upload, rather than a temp/owner-scoped prefix.
        var listingId = Guid.NewGuid();

        var (imageUrls, uploadError) = await BuildImageUrlsAsync(dto.ExistingImageUrls, dto.Photos, $"listings/{listingId}");
        if (uploadError is not null) return uploadError;

        var listing = new Listing
        {
            Id = listingId,
            OwnerId = userId,
            Title = dto.Title,
            Description = dto.Description,
            ListingType = dto.ListingType,
            PropertyType = dto.PropertyType,
            Price = dto.Price,
            PriceOnRequest = dto.PriceOnRequest,
            Currency = dto.Currency,
            BrokerageId = dto.BrokerageId,
            Address = new ListingAddress
            {
                Street = dto.Street,
                Colonia = dto.Colonia ?? string.Empty,
                City = dto.City,
                State = dto.State,
                ZipCode = dto.ZipCode ?? string.Empty,
                Country = dto.Country
            },
            Latitude = dto.Latitude,
            Longitude = dto.Longitude,
            Bedrooms = dto.Bedrooms,
            Bathrooms = dto.Bathrooms,
            AreaSqFt = dto.AreaSqFt,
            YearBuilt = dto.YearBuilt,
            ParkingSpaces = dto.ParkingSpaces,
            ParkingIsCovered = dto.ParkingIsCovered,
            Floors = dto.Floors,
            LotSizeSqm = dto.LotSizeSqm,
            GardenSizeSqm = dto.GardenSizeSqm,
            HasHeatingCooling = dto.HasHeatingCooling,
            HasRoofGarden = dto.HasRoofGarden,
            HoaFee = dto.HoaFee,
            VideoTourUrl = dto.VideoTourUrl,
            ConstructionCondition = dto.ConstructionCondition,
            FacadeOrientation = dto.FacadeOrientation,
            HasNaturalGas = dto.HasNaturalGas,
            HasLpGas = dto.HasLpGas,
            HasCistern = dto.HasCistern,
            CisternCapacityLiters = dto.CisternCapacityLiters,
            HasWell = dto.HasWell,
            HasKitchen = dto.HasKitchen,
            HasLivingRoom = dto.HasLivingRoom,
            HasDiningRoom = dto.HasDiningRoom,
            HasPool = dto.HasPool,
            HasTerrace = dto.HasTerrace,
            HasBalcony = dto.HasBalcony,
            HasServiceRoom = dto.HasServiceRoom,
            HasLaundryArea = dto.HasLaundryArea,
            HasStorageRoom = dto.HasStorageRoom,
            HasGym = dto.HasGym,
            HasSecurity = dto.HasSecurity,
            HasElevator = dto.HasElevator,
            HasBbqArea = dto.HasBbqArea,
            LandUseZoning = dto.LandUseZoning,
            LandUseCategoryId = dto.LandUseCategoryId,
            LandTenure = dto.LandTenure,
            HasEjidalCertificate = dto.HasEjidalCertificate,
            CosCoefficient = dto.CosCoefficient,
            CusCoefficient = dto.CusCoefficient,
            MaxHeightMeters = dto.MaxHeightMeters,
            IsFreeOfLiens = dto.IsFreeOfLiens,
            HasPropertyTaxDebt = dto.HasPropertyTaxDebt,
            HasWaterDebt = dto.HasWaterDebt,
            AcceptsCashPayment = dto.AcceptsCashPayment,
            AcceptsBankFinancing = dto.AcceptsBankFinancing,
            AcceptsInfonavitFovissste = dto.AcceptsInfonavitFovissste,
            FrontageWidthMeters = dto.FrontageWidthMeters,
            FrontageDepthMeters = dto.FrontageDepthMeters,
            CommercialUnitCount = dto.CommercialUnitCount,
            HasApartmentUnit = dto.HasApartmentUnit,
            HasPotableWater = dto.HasPotableWater,
            HasDrainage = dto.HasDrainage,
            HasElectricity = dto.HasElectricity,
            HasThreePhaseElectricity = dto.HasThreePhaseElectricity,
            HasTelecomService = dto.HasTelecomService,
            HasVehicleAccess = dto.HasVehicleAccess,
            HasPavedStreet = dto.HasPavedStreet,
            IsDeadEndStreet = dto.IsDeadEndStreet,
            AccessPointLatitude = dto.AccessPointLatitude,
            AccessPointLongitude = dto.AccessPointLongitude,
            HasNearbyUTurn = dto.HasNearbyUTurn,
            IsCornerLot = dto.IsCornerLot,
            StreetFrontageCount = dto.StreetFrontageCount,
            PrimaryVialidadType = dto.PrimaryVialidadType,
            LotShape = dto.LotShape,
            Topography = dto.Topography,
            IsFloodRiskZone = dto.IsFloodRiskZone,
            CadastralValue = dto.CadastralValue,
            Images = imageUrls.Select((url, idx) => new ListingImage
            {
                Url = url,
                IsPrimary = idx == 0,
                SortOrder = idx
            }).ToList()
        };

        listing.PriceHistory.Add(new ListingPriceHistory
        {
            ListingId = listing.Id,
            Price = listing.Price,
            Currency = listing.Currency,
            RecordedAt = listing.CreatedAt
        });

        _db.Listings.Add(listing);
        await _db.SaveChangesAsync();

        var created = await _db.Listings
            .Include(l => l.Images).Include(l => l.Owner).Include(l => l.Address).Include(l => l.LandUseCategory)
            .FirstAsync(l => l.Id == listing.Id);

        var createdDto = created.ToDto(isAuthenticated: true);
        // ListingService.create() splices this response straight into the same client-side
        // listings signal the company filter reads, so it needs OwnerCompany just like Search.
        await _ownerAgentLookup.AttachOwnerAgentDetailsAsync([createdDto]);

        // Best-effort, same as AgentsController's review-notification email: the listing is
        // already saved, so a failure here must never turn into an error response for it. Unlike
        // that email (always exactly one recipient), this one fans out to every matching saved
        // search and is awaited inline before responding — fine at this app's current scale, but
        // a real bottleneck once the saved-searches table is large; a background job/queue would
        // be the right fix then, not something to build ahead of actual need here.
        await NotifySavedSearchesAsync(listing);

        // Sequential, not parallel with the notification above: both go through this same scoped
        // _db instance, which isn't thread-safe for concurrent operations (same reasoning as
        // ViabilityAnalysisService.AnalyzeAsync's own sequential _db calls).
        await ViabilityMatchRecomputer.RecomputeAsync(_db, _viabilityAnalysis, _logger, created, cancellationToken);

        return CreatedAtAction(nameof(GetById), new { id = listing.Id }, createdDto);
    }

    // Emails every user whose saved search matches this brand-new listing (skipping the
    // listing's own owner, in case they also happen to have a matching saved search). Only
    // Create calls this — Update deliberately doesn't re-run it, so an edit that lowers a
    // listing's price into a saved search's range (a real, likely-common scenario, not just an
    // edge case) won't trigger an alert. Left out to keep the matching trigger simple; worth
    // revisiting if saved-search alerts turn out to matter more for price drops than for new listings.
    private async Task NotifySavedSearchesAsync(Listing listing)
    {
        var matches = await _db.SavedSearches
            .Include(s => s.User)
            .Where(s =>
                s.UserId != listing.OwnerId &&
                (s.ListingType == null || s.ListingType == listing.ListingType) &&
                (s.PropertyType == null || s.PropertyType == listing.PropertyType) &&
                (s.MinPrice == null || listing.Price >= s.MinPrice) &&
                (s.MaxPrice == null || listing.Price <= s.MaxPrice) &&
                (s.MinBedrooms == null || listing.Bedrooms >= s.MinBedrooms) &&
                (s.MinBathrooms == null || listing.Bathrooms >= s.MinBathrooms) &&
                (s.City == null || s.City.ToLower() == listing.Address!.City.ToLower()))
            // Caps the worst case for the synchronous per-request email loop below — without
            // this, a widely-matched search criteria (e.g. no filters at all) could block the
            // response for as long as it takes to attempt hundreds of SMTP sends one at a time.
            .Take(200)
            .ToListAsync();

        foreach (var match in matches)
        {
            if (match.User is null || string.IsNullOrWhiteSpace(match.User.Email)) continue;

            try
            {
                var subject = $"New listing matches your saved search \"{match.Name}\" on RealEstateApp";
                var body =
                    $"A new listing matches your saved search \"{match.Name}\":\n\n" +
                    $"{listing.Title}\n{listing.Address!.ToEmailLine()}\n{listing.Currency} {listing.Price}\n\n" +
                    "Log in to RealEstateApp to see it.";
                await _emailService.SendAsync(match.User.Email, match.User.FirstName, subject, body);
            }
            // NullReferenceException included alongside the SMTP/formatting failures this filter
            // was written for — same reasoning as InquiriesController.SendFactSheetLinkAsync:
            // this runs before Create()'s response is returned, so any exception here would
            // otherwise turn an already-saved listing into a failed request.
            catch (Exception ex) when (ex is SmtpException or FormatException or ArgumentException or InvalidOperationException or NullReferenceException)
            {
                _logger.LogError(ex, "Failed to send saved-search alert email to user {UserId} for saved search {SavedSearchId}", match.UserId, match.Id);
            }
        }
    }

    [Authorize(Roles = "Owner")]
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ListingDto>> Update(Guid id, [FromForm] ListingUpdateDto dto, CancellationToken cancellationToken)
    {
        if (!dto.PriceOnRequest && dto.Price <= 0)
        {
            return BadRequest(new { message = "Price must be greater than 0, or mark the listing as price-on-request." });
        }

        var listing = await _db.Listings.Include(l => l.Images).Include(l => l.Address).Include(l => l.LandUseCategory).FirstOrDefaultAsync(l => l.Id == id);
        if (listing is null) return NotFound();
        var userId = User.GetUserId();
        if (listing.OwnerId != userId) return Forbid();

        if (dto.BrokerageId.HasValue && !await _agentsDb.Agents.AnyAsync(a => a.UserId == userId && a.AgentBrokerages.Any(ab => ab.BrokerageId == dto.BrokerageId)))
            return BadRequest(new { message = "You can only publish a listing under a brokerage you belong to." });

        // Captured before the fields below overwrite them, so RecordPriceChangeIfNeeded can
        // tell whether this edit actually changed the price/currency — an edit that leaves
        // them untouched must not add a new history row every time the listing is saved.
        var previousPrice = listing.Price;
        var previousCurrency = listing.Currency;

        // Upload before touching any existing rows, so a failed upload never destroys photos
        // that were already saved.
        var (imageUrls, uploadError) = await BuildImageUrlsAsync(dto.ExistingImageUrls, dto.Photos, $"listings/{id}");
        if (uploadError is not null) return uploadError;

        listing.Title = dto.Title;
        listing.Description = dto.Description;
        listing.ListingType = dto.ListingType;
        listing.PropertyType = dto.PropertyType;
        listing.Status = dto.Status;
        listing.Price = dto.Price;
        listing.PriceOnRequest = dto.PriceOnRequest;
        listing.Currency = dto.Currency;
        listing.BrokerageId = dto.BrokerageId;
        // Every listing gets an Address at creation and the FK is required — same trust level
        // as every other Address access in this controller (no ??= fallback: constructing a
        // fresh ListingAddress here if one were somehow missing would collide with the existing
        // row's PK on save, turning a clear NullReferenceException into a confusing
        // DbUpdateException instead of actually fixing anything).
        listing.Address!.Street = dto.Street;
        listing.Address.Colonia = dto.Colonia ?? string.Empty;
        listing.Address.City = dto.City;
        listing.Address.State = dto.State;
        listing.Address.ZipCode = dto.ZipCode ?? string.Empty;
        listing.Address.Country = dto.Country;
        listing.Latitude = dto.Latitude;
        listing.Longitude = dto.Longitude;
        listing.Bedrooms = dto.Bedrooms;
        listing.Bathrooms = dto.Bathrooms;
        listing.AreaSqFt = dto.AreaSqFt;
        listing.YearBuilt = dto.YearBuilt;
        listing.ParkingSpaces = dto.ParkingSpaces;
        listing.ParkingIsCovered = dto.ParkingIsCovered;
        listing.Floors = dto.Floors;
        listing.LotSizeSqm = dto.LotSizeSqm;
        listing.GardenSizeSqm = dto.GardenSizeSqm;
        listing.HasHeatingCooling = dto.HasHeatingCooling;
        listing.HasRoofGarden = dto.HasRoofGarden;
        listing.HoaFee = dto.HoaFee;
        listing.VideoTourUrl = dto.VideoTourUrl;
        listing.ConstructionCondition = dto.ConstructionCondition;
        listing.FacadeOrientation = dto.FacadeOrientation;
        listing.HasNaturalGas = dto.HasNaturalGas;
        listing.HasLpGas = dto.HasLpGas;
        listing.HasCistern = dto.HasCistern;
        listing.CisternCapacityLiters = dto.CisternCapacityLiters;
        listing.HasWell = dto.HasWell;
        listing.HasKitchen = dto.HasKitchen;
        listing.HasLivingRoom = dto.HasLivingRoom;
        listing.HasDiningRoom = dto.HasDiningRoom;
        listing.HasPool = dto.HasPool;
        listing.HasTerrace = dto.HasTerrace;
        listing.HasBalcony = dto.HasBalcony;
        listing.HasServiceRoom = dto.HasServiceRoom;
        listing.HasLaundryArea = dto.HasLaundryArea;
        listing.HasStorageRoom = dto.HasStorageRoom;
        listing.HasGym = dto.HasGym;
        listing.HasSecurity = dto.HasSecurity;
        listing.HasElevator = dto.HasElevator;
        listing.HasBbqArea = dto.HasBbqArea;
        listing.LandUseZoning = dto.LandUseZoning;
        listing.LandUseCategoryId = dto.LandUseCategoryId;
        listing.LandTenure = dto.LandTenure;
        listing.HasEjidalCertificate = dto.HasEjidalCertificate;
        listing.CosCoefficient = dto.CosCoefficient;
        listing.CusCoefficient = dto.CusCoefficient;
        listing.MaxHeightMeters = dto.MaxHeightMeters;
        listing.IsFreeOfLiens = dto.IsFreeOfLiens;
        listing.HasPropertyTaxDebt = dto.HasPropertyTaxDebt;
        listing.HasWaterDebt = dto.HasWaterDebt;
        listing.AcceptsCashPayment = dto.AcceptsCashPayment;
        listing.AcceptsBankFinancing = dto.AcceptsBankFinancing;
        listing.AcceptsInfonavitFovissste = dto.AcceptsInfonavitFovissste;
        listing.FrontageWidthMeters = dto.FrontageWidthMeters;
        listing.FrontageDepthMeters = dto.FrontageDepthMeters;
        listing.CommercialUnitCount = dto.CommercialUnitCount;
        listing.HasApartmentUnit = dto.HasApartmentUnit;
        listing.HasPotableWater = dto.HasPotableWater;
        listing.HasDrainage = dto.HasDrainage;
        listing.HasElectricity = dto.HasElectricity;
        listing.HasThreePhaseElectricity = dto.HasThreePhaseElectricity;
        listing.HasTelecomService = dto.HasTelecomService;
        listing.HasVehicleAccess = dto.HasVehicleAccess;
        listing.HasPavedStreet = dto.HasPavedStreet;
        listing.IsDeadEndStreet = dto.IsDeadEndStreet;
        listing.AccessPointLatitude = dto.AccessPointLatitude;
        listing.AccessPointLongitude = dto.AccessPointLongitude;
        listing.HasNearbyUTurn = dto.HasNearbyUTurn;
        listing.IsCornerLot = dto.IsCornerLot;
        listing.StreetFrontageCount = dto.StreetFrontageCount;
        listing.PrimaryVialidadType = dto.PrimaryVialidadType;
        listing.LotShape = dto.LotShape;
        listing.Topography = dto.Topography;
        listing.IsFloodRiskZone = dto.IsFloodRiskZone;
        listing.CadastralValue = dto.CadastralValue;
        listing.UpdatedAt = DateTime.UtcNow;
        RecordPriceChangeIfNeeded(listing, previousPrice, previousCurrency);

        _db.ListingImages.RemoveRange(listing.Images);
        listing.Images.Clear();
        await _db.SaveChangesAsync();

        foreach (var (url, idx) in imageUrls.Select((url, idx) => (url, idx)))
        {
            _db.ListingImages.Add(new ListingImage
            {
                ListingId = listing.Id,
                Url = url,
                IsPrimary = idx == 0,
                SortOrder = idx
            });
        }

        await _db.SaveChangesAsync();
        // The lot-context fields this edit may have just changed (frontage, utilities, land use,
        // etc.) all feed BuildLotContext/AnalyzeAsync above — a stale cached score would otherwise
        // outlive the edit for up to ViabilityPreviewCacheDuration.
        _cache.Remove(ViabilityPreviewCache.Key(id));

        // Same reasoning as Create: sequential, not parallel with anything else touching _db.
        await ViabilityMatchRecomputer.RecomputeAsync(_db, _viabilityAnalysis, _logger, listing, cancellationToken);

        var updatedDto = listing.ToDto(isAuthenticated: true);
        // Same reason as Create: ListingService.update() splices this response into the
        // client-side listings signal, overwriting whatever OwnerCompany Search had attached.
        await _ownerAgentLookup.AttachOwnerAgentDetailsAsync([updatedDto]);
        return Ok(updatedDto);
    }

    // Adds a price-history row only if this edit actually changed the price or currency —
    // called after both fields are assigned, so it reads the listing's own new values rather
    // than needing them passed in separately.
    private void RecordPriceChangeIfNeeded(Listing listing, decimal previousPrice, string previousCurrency)
    {
        if (listing.Price == previousPrice && listing.Currency == previousCurrency) return;

        _db.ListingPriceHistories.Add(new ListingPriceHistory
        {
            ListingId = listing.Id,
            Price = listing.Price,
            Currency = listing.Currency,
            RecordedAt = listing.UpdatedAt
        });
    }

    // Narrow endpoint for the map's "editar ubicación" pin-drag flow (map-view.component.ts) —
    // moving just the marker shouldn't require resubmitting the full listing form (photos,
    // price, etc. that Update above expects). Owner-only, same as Update: no Admin override,
    // so an admin can't reposition a listing they don't own.
    [Authorize(Roles = "Owner")]
    [HttpPatch("{id:guid}/location")]
    public async Task<ActionResult<ListingDto>> UpdateLocation(Guid id, ListingLocationUpdateDto dto)
    {
        var listing = await _db.Listings.Include(l => l.Images).Include(l => l.Address).FirstOrDefaultAsync(l => l.Id == id);
        if (listing is null) return NotFound();
        if (listing.OwnerId != User.GetUserId()) return Forbid();

        listing.Latitude = dto.Latitude;
        listing.Longitude = dto.Longitude;
        listing.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        // Lat/lng feed AnalyzeAsync directly — moving the pin anywhere invalidates every signal
        // the cached analysis computed from the old position.
        _cache.Remove(ViabilityPreviewCache.Key(id));

        var updatedDto = listing.ToDto(isAuthenticated: true);
        await _ownerAgentLookup.AttachOwnerAgentDetailsAsync([updatedDto]);
        return Ok(updatedDto);
    }

    // Admin added alongside the existing owner path, not in place of it: an admin moderating
    // someone else's listing doesn't hold the Owner role, and Owner-role visitors must keep
    // being able to delete their own listings exactly as before.
    [Authorize(Roles = "Owner,Admin")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var listing = await _db.Listings.FindAsync(id);
        if (listing is null) return NotFound();
        if (listing.OwnerId != User.GetUserId() && !User.IsInRole("Admin")) return Forbid();

        // Soft delete keeps the listing (and its inquiries/favorites) for history
        listing.Status = ListingStatus.Removed;
        listing.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // Owner/Admin toggle between Active and SoldOrRented — the "Marcar como vendida/rentada" /
    // "Reactivar" buttons on the listing detail page. A SoldOrRented listing is excluded from
    // Search above (same ListingStatus.Active gate as the price-per-sqm endpoints) so it drops
    // out of public results and the map, but stays reachable by its own direct link/QR and in the
    // owner's own listing list — same "keep it, just stop surfacing it" treatment Delete gives a
    // Removed listing, one step short of actually deleting it.
    [Authorize(Roles = "Owner,Admin")]
    [HttpPatch("{id:guid}/status")]
    public async Task<ActionResult<ListingDto>> UpdateStatus(Guid id, ListingStatusUpdateDto dto)
    {
        var listing = await _db.Listings.FindAsync(id);
        if (listing is null) return NotFound();
        if (listing.OwnerId != User.GetUserId() && !User.IsInRole("Admin")) return Forbid();
        if (listing.Status == ListingStatus.Removed) return BadRequest(new { message = "This listing was deleted." });

        listing.Status = dto.Sold ? ListingStatus.SoldOrRented : ListingStatus.Active;
        listing.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var updated = await _db.Listings
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .Include(l => l.Address)
            .FirstAsync(l => l.Id == id);
        var updatedDto = updated.ToDto(isAuthenticated: true);
        await _ownerAgentLookup.AttachOwnerAgentDetailsAsync([updatedDto]);
        return Ok(updatedDto);
    }

    // Admin-only reassignment of a listing's ownership — e.g. correcting a listing entered
    // under the wrong account, or handing off an agent's book when they leave. The listing's
    // OwnerId must point at a real ApplicationUser (the same id every owner-only endpoint
    // authenticates as), so only an Agent with a linked UserId can receive one — a
    // directory-only Agent row (no account of its own) can't become a listing's owner.
    [Authorize(Roles = "Admin")]
    [HttpPatch("{id:guid}/transfer")]
    public async Task<ActionResult<ListingDto>> Transfer(Guid id, ListingTransferDto dto)
    {
        var listing = await _db.Listings.FindAsync(id);
        if (listing is null) return NotFound();

        var agent = await _agentsDb.Agents.FirstOrDefaultAsync(a => a.Id == dto.AgentId && !a.IsDeleted);
        if (agent is null) return NotFound(new { message = "Agent not found." });
        if (agent.UserId is null) return BadRequest(new { message = "This agent isn't linked to a user account yet." });

        var previousOwnerId = listing.OwnerId;
        listing.OwnerId = agent.UserId.Value;
        listing.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        // Both the old and new owner's cached agent-card info (company/photo shown on this
        // listing) are keyed by OwnerId — stale either one would show the wrong agent's details
        // until the cache's own expiry.
        _ownerAgentLookup.Evict(previousOwnerId);
        _ownerAgentLookup.Evict(listing.OwnerId);

        var updated = await _db.Listings
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .Include(l => l.Address)
            .FirstAsync(l => l.Id == id);
        var updatedDto = updated.ToDto(isAuthenticated: true);
        await _ownerAgentLookup.AttachOwnerAgentDetailsAsync([updatedDto]);
        return Ok(updatedDto);
    }

    // Admin-only, and deliberately a separate narrow endpoint rather than folded into Update
    // above: Update's authorization requires the caller to be the listing's exact OwnerId (no
    // Admin override), which an admin swapping in the real property owner's contact info —
    // typically for a listing they don't themselves own — would otherwise never pass. Keeping
    // this endpoint scoped to only these four fields means it can't be used to edit anything else
    // on a listing that isn't the caller's own.
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:guid}/owner-contact")]
    public async Task<ActionResult<ListingDto>> UpdateOwnerContact(Guid id, UpdateListingOwnerContactDto dto)
    {
        // Without this, an admin could hide the agent card and leave the public listing page with
        // no usable contact at all (a blank name/no button) — the one piece of information a
        // visitor actually needs is an email to write to.
        if (dto.HideAgentContact && string.IsNullOrWhiteSpace(dto.OwnerContactEmail))
        {
            return BadRequest(new { message = "An owner email is required to hide the agent's contact." });
        }

        var listing = await _db.Listings
            .Include(l => l.Images)
            .Include(l => l.Owner)
            .Include(l => l.Address)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (listing is null) return NotFound();

        listing.HideAgentContact = dto.HideAgentContact;
        listing.OwnerContactName = dto.OwnerContactName?.Trim();
        listing.OwnerContactPhone = dto.OwnerContactPhone?.Trim();
        listing.OwnerContactEmail = dto.OwnerContactEmail?.Trim();
        listing.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        // Gives the real owner a /owners/{id} directory profile right away — inactive (Owner.
        // UserId stays null) until someone registers an account with this same email (see
        // AuthController.Register, which claims a matching inactive row instead of leaving it
        // orphaned). OwnersController.GetListings/CountListingsAsync match this listing to that
        // profile by OwnerContactEmail, not Listing.OwnerId, so it works whether or not the row is
        // ever claimed. Only created, never overwritten — an existing (possibly already-claimed)
        // profile's own name/phone must never be clobbered by whatever an admin typed here.
        if (dto.HideAgentContact && !string.IsNullOrWhiteSpace(dto.OwnerContactEmail))
        {
            var normalizedEmail = dto.OwnerContactEmail.Trim();
            var hasOwnerProfile = await _agentsDb.Owners.AnyAsync(o => o.Email.ToLower() == normalizedEmail.ToLower());
            if (!hasOwnerProfile)
            {
                _agentsDb.Owners.Add(new Owner
                {
                    UserId = null,
                    Name = dto.OwnerContactName?.Trim() ?? string.Empty,
                    Email = normalizedEmail,
                    Phone = dto.OwnerContactPhone?.Trim() ?? string.Empty
                });
                try
                {
                    await _agentsDb.SaveChangesAsync();
                }
                catch (DbUpdateException)
                {
                    // Another request (a second listing getting the same owner's email set
                    // around the same time) won the AnyAsync-then-insert race and already created
                    // this row — the unique index on Email caught it. Already exactly the
                    // outcome this block was trying to reach, so this is a no-op, not a failure.
                }
            }
        }

        var updatedDto = listing.ToDto(isAuthenticated: true);
        await _ownerAgentLookup.AttachOwnerAgentDetailsAsync([updatedDto]);
        return Ok(updatedDto);
    }

    // Sends the visitor's message straight to the real property owner's email (set via
    // UpdateOwnerContact above) — unlike the agent-contact flow (InquiriesController.Create), the
    // owner typically has no account/dashboard here to read inquiries from, so this has to be a
    // direct email. Same shape as AgentsController.Contact/OwnersController.Contact: anonymous,
    // rate-limited. Unlike those two, it ALSO persists an Inquiry row (flagged
    // IsOwnerContactNotification) purely so an Admin has a record of it in /mensajes — the owner
    // being emailed has no such view of their own.
    [EnableRateLimiting("contact")]
    [HttpPost("{id:guid}/contact-owner")]
    public async Task<IActionResult> ContactOwner(Guid id, ContactOwnerDto dto)
    {
        var listing = await _db.Listings.FindAsync(id);
        if (listing is null) return NotFound();

        if (!listing.HideAgentContact || string.IsNullOrWhiteSpace(listing.OwnerContactEmail))
            return NotFound();

        _db.Inquiries.Add(new Inquiry
        {
            ListingId = id,
            SenderId = User.TryGetUserId(),
            SenderName = dto.Name,
            SenderEmail = dto.Email,
            SenderPhone = dto.Phone,
            Message = dto.Message,
            IsOwnerContactNotification = true
        });
        await _db.SaveChangesAsync();

        var subject = $"New inquiry from {StripControlCharacters(dto.Name)} via RealEstateApp";
        var body =
            $"You have a new message from a potential client on RealEstateApp, about \"{listing.Title}\".\n\n" +
            $"Name: {dto.Name}\n" +
            $"Phone: {dto.Phone}\n" +
            $"Email: {dto.Email}\n\n" +
            $"Message:\n{dto.Message}";

        // Best-effort: the real owner usually has no account/dashboard here to look the listing
        // up on later, so attaching its fact sheet (specs, photos, address) gives them the full
        // picture right in the inbox. A failure here (a broken photo URL, a transient S3 hiccup)
        // must never block the contact email itself — the message still goes out, just without
        // the attachment.
        EmailAttachment? factSheetAttachment = null;
        try
        {
            var pdfBytes = await _factSheetBuilder.BuildAsync(listing);
            factSheetAttachment = new EmailAttachment(pdfBytes, $"ficha-tecnica-{listing.Id}.pdf", "application/pdf");
        }
        // Not a real failure: the visitor closed the tab or navigated away mid-request, which
        // aborts the in-flight photo downloads — logging that as an error would just be noise in
        // Sentry/the admin error log for something nobody did wrong.
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to build the fact-sheet PDF for listing {ListingId}'s owner-contact email", id);
        }

        try
        {
            await _emailService.SendAsync(listing.OwnerContactEmail, listing.OwnerContactName ?? string.Empty, subject, body, factSheetAttachment);
        }
        catch (Exception ex) when (ex is SmtpException or FormatException or ArgumentException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to send contact email to listing {ListingId}'s owner contact", id);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { message = "Could not send the message right now. Please try again." });
        }

        return NoContent();
    }

    // Removes CR/LF (and other control characters) so a Subject built from user input can never
    // hit MailMessage's "not in the form required for a subject" ArgumentException — same
    // reasoning/implementation as AgentsController/OwnersController's own copy.
    private static string StripControlCharacters(string value) =>
        new(value.Where(c => !char.IsControl(c)).ToArray());

    // Combines already-hosted photo URLs (pasted links, or S3 URLs kept from a previous edit)
    // with newly uploaded files, uploading the latter to S3 and returning one ordered list —
    // existing photos first, then new ones in selection order. The first URL is the primary
    // photo. Returns an error result as-is if any file fails validation or the S3 upload fails.
    private const int MaxPhotosPerListing = 20;

    private async Task<(List<string> Urls, ActionResult? Error)> BuildImageUrlsAsync(
        List<string>? existingImageUrls, List<IFormFile>? photos, string keyPrefix)
    {
        var urls = new List<string>(existingImageUrls ?? new List<string>());
        var totalCount = urls.Count + (photos?.Count ?? 0);
        if (totalCount > MaxPhotosPerListing)
        {
            return (urls, BadRequest(new { message = $"A listing can have at most {MaxPhotosPerListing} photos." }));
        }

        if (photos is null || photos.Count == 0) return (urls, null);

        var result = await _photoUploadService.UploadManyAsync(photos, keyPrefix);
        if (result.ErrorKind is not null) return (urls, result.ErrorKind.Value.ToActionResult(this));

        urls.AddRange(result.Urls);
        return (urls, null);
    }
}
