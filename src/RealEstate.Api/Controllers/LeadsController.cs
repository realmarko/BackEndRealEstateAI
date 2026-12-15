using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RealEstate.Api.Data;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

// Anonymous lead capture for people outside the system entirely — unlike Agents/Owners/
// Listings' own Contact endpoints (which email an EXISTING agent/owner about an existing
// listing), there's no existing record here to attach to, so the submission itself is
// persisted (see Lead's own doc comment) and a best-effort notification email goes to the
// business inbox (LeadsOptions.NotificationEmail), not to the submitter.
[ApiController]
[Route("api/leads")]
public class LeadsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IEmailService _emailService;
    private readonly LeadsOptions _options;
    private readonly ILogger<LeadsController> _logger;
    private readonly IEvaluacionCadenasService _evaluacionCadenasService;
    private readonly IGoogleMapsLinkResolverService _mapsLinkResolverService;
    private readonly IPoiProximityService _poiProximityService;

    public LeadsController(
        ApplicationDbContext db,
        IEmailService emailService,
        IOptions<LeadsOptions> options,
        ILogger<LeadsController> logger,
        IEvaluacionCadenasService evaluacionCadenasService,
        IGoogleMapsLinkResolverService mapsLinkResolverService,
        IPoiProximityService poiProximityService)
    {
        _db = db;
        _emailService = emailService;
        _options = options.Value;
        _logger = logger;
        _evaluacionCadenasService = evaluacionCadenasService;
        _mapsLinkResolverService = mapsLinkResolverService;
        _poiProximityService = poiProximityService;
    }

    // POST /api/leads/sellers — the "Vende tu terreno a cadenas comerciales" landing page's form.
    [HttpPost("sellers")]
    [EnableRateLimiting("contact")]
    public async Task<IActionResult> CreateSellerLead(SellerLeadCreateDto dto)
    {
        var lead = new Lead
        {
            Name = dto.Name.Trim(),
            Phone = dto.Phone.Trim(),
            Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim(),
            Location = dto.Location.Trim(),
            LotSizeSqm = dto.LotSizeSqm,
            AskingPrice = dto.AskingPrice,
            Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim()
        };
        _db.Leads.Add(lead);
        await _db.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(_options.NotificationEmail))
        {
            var subject = $"Nuevo terreno disponible: {StripControlCharacters(lead.Name)}";
            var body =
                $"Nuevo lead de vendedor de terreno en Espacial.com.mx.\n\n" +
                $"Nombre: {lead.Name}\n" +
                $"Teléfono: {lead.Phone}\n" +
                $"Email: {lead.Email ?? "(no proporcionado)"}\n" +
                $"Ubicación: {lead.Location}\n" +
                $"Tamaño del terreno (m²): {(lead.LotSizeSqm.HasValue ? lead.LotSizeSqm.Value.ToString("N0") : "No sabe")}\n" +
                $"Precio esperado: {(lead.AskingPrice.HasValue ? lead.AskingPrice.Value.ToString("N0") : "No sabe")}\n" +
                (string.IsNullOrWhiteSpace(lead.Notes) ? "" : $"\nNotas:\n{lead.Notes}");

            try
            {
                await _emailService.SendAsync(_options.NotificationEmail, "Espacial.com.mx", subject, body);
            }
            catch (Exception ex) when (ex is SmtpException or FormatException or ArgumentException or InvalidOperationException)
            {
                // Same reasoning as ListingsController.ContactOwner: the Lead row above is the
                // real record of this submission — a failed notification email never loses it,
                // just delays whoever would have acted on the email.
                _logger.LogError(ex, "Failed to send lead notification email for lead {LeadId}", lead.Id);
            }
        }

        return NoContent();
    }

    // POST /api/leads — Admin-only counterpart to CreateSellerLead above, for a terreno the
    // operator got by phone, WhatsApp or in person (field prospecting per the business plan's own
    // Fase 1) rather than through the public /vende-tu-terreno form. No notification email here —
    // unlike the public form, the admin entering this already knows about it; the subject of that
    // email is themselves.
    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<LeadDto>> Create(SellerLeadCreateDto dto)
    {
        var lead = new Lead
        {
            Name = dto.Name.Trim(),
            Phone = dto.Phone.Trim(),
            Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim(),
            Location = dto.Location.Trim(),
            LotSizeSqm = dto.LotSizeSqm,
            AskingPrice = dto.AskingPrice,
            Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim()
        };
        _db.Leads.Add(lead);
        await _db.SaveChangesAsync();

        return Ok(ToDto(lead));
    }

    // GET /api/leads?status=&page=&pageSize= — the CRM list behind /admin/captacion-terrenos.
    // Oldest-status-first ordering would bury new submissions, so newest-first (CreatedAt desc)
    // regardless of filter — this is a single-operator funnel today, not a shared queue where
    // "oldest untouched" order would matter.
    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<PagedResult<LeadDto>>> List(
        [FromQuery] LeadStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var query = _db.Leads.AsNoTracking().AsQueryable();
        if (status.HasValue) query = query.Where(l => l.Status == status.Value);

        var totalCount = await query.CountAsync();

        var safePage = Math.Max(page, 1);
        var safePageSize = Math.Clamp(pageSize, 1, 100);

        var items = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(l => new LeadDto
            {
                Id = l.Id,
                CreatedAt = l.CreatedAt,
                Name = l.Name,
                Phone = l.Phone,
                Email = l.Email,
                Location = l.Location,
                LotSizeSqm = l.LotSizeSqm,
                AskingPrice = l.AskingPrice,
                Notes = l.Notes,
                Status = l.Status,
                InternalNotes = l.InternalNotes,
                DiscardReason = l.DiscardReason,
                UpdatedAt = l.UpdatedAt,
                FrenteM = l.FrenteM,
                FondoM = l.FondoM,
                EsEsquina = l.EsEsquina,
                NumVialidadesPrincipales = l.NumVialidadesPrincipales,
                Regimen = l.Regimen == null ? null : l.Regimen.Value.ToString(),
                LibreGravamen = l.LibreGravamen,
                UsoSueloCompatible = l.UsoSueloCompatible,
                CallePavimentada = l.CallePavimentada,
                Latitude = l.Latitude,
                Longitude = l.Longitude
            })
            .ToListAsync();

        return Ok(new PagedResult<LeadDto> { Items = items, Page = safePage, PageSize = safePageSize, TotalCount = totalCount });
    }

    // PATCH /api/leads/{id} — the CRM detail panel's save button sends the lead's whole editable
    // state every time (status, internal notes, discard reason), not a partial patch — simpler
    // than null-means-unchanged semantics for a form with exactly one save action.
    [HttpPatch("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<LeadDto>> Update(Guid id, LeadUpdateDto dto)
    {
        var lead = await _db.Leads.FirstOrDefaultAsync(l => l.Id == id);
        if (lead is null) return NotFound();

        if (dto.Status.HasValue) lead.Status = dto.Status.Value;
        lead.InternalNotes = string.IsNullOrWhiteSpace(dto.InternalNotes) ? null : dto.InternalNotes.Trim();
        // Only meaningful once discarded, but not force-cleared on a non-Descartado status here —
        // the admin may flip back and forth while deciding, and the reason they already typed
        // shouldn't vanish just because they haven't saved the final status yet.
        lead.DiscardReason = string.IsNullOrWhiteSpace(dto.DiscardReason) ? null : dto.DiscardReason.Trim();
        lead.LotSizeSqm = dto.LotSizeSqm;
        lead.FrenteM = dto.FrenteM;
        lead.FondoM = dto.FondoM;
        lead.EsEsquina = dto.EsEsquina;
        lead.NumVialidadesPrincipales = dto.NumVialidadesPrincipales;
        lead.Regimen = dto.Regimen;
        lead.LibreGravamen = dto.LibreGravamen;
        lead.UsoSueloCompatible = dto.UsoSueloCompatible;
        lead.CallePavimentada = dto.CallePavimentada;
        lead.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        return Ok(ToDto(lead));
    }

    // PUT /api/leads/{id}/location — resolves a pasted Google Maps link into Lead.Latitude/
    // Longitude (see LeadLocationUpdateDto's own comment on why this is a separate endpoint from
    // the whole-form PATCH above: a bad/unresolvable link needs its own clear error, not to fail
    // silently alongside unrelated ficha fields).
    [HttpPut("{id:guid}/location")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<LeadDto>> SetLocation(Guid id, LeadLocationUpdateDto dto, CancellationToken cancellationToken)
    {
        var lead = await _db.Leads.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (lead is null) return NotFound();

        var resolution = await _mapsLinkResolverService.TryResolveAsync(dto.MapsLink, cancellationToken);
        if (resolution.Coordinates is null)
        {
            return BadRequest(new
            {
                message = resolution.LinkFound
                    ? "No se pudieron leer coordenadas de ese link de Google Maps."
                    : "Pega un link de Google Maps válido (ej. https://maps.app.goo.gl/...)."
            });
        }

        lead.Latitude = resolution.Coordinates.Lat;
        lead.Longitude = resolution.Coordinates.Lng;
        lead.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(ToDto(lead));
    }

    // GET /api/leads/{id}/poi-proximity — "qué hay cerca" anchor-business counts at 500 m/1000 m
    // around the lead's resolved location (see PoiProximityService). Requires SetLocation above to
    // have run first; a lead with no coordinates yet gets a clear 400, not a confusing empty report.
    [HttpGet("{id:guid}/poi-proximity")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<List<PoiCategoryResultDto>>> PoiProximity(Guid id, CancellationToken cancellationToken)
    {
        var lead = await _db.Leads.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (lead is null) return NotFound();
        if (lead.Latitude is null || lead.Longitude is null)
            return BadRequest(new { message = "Este lead no tiene ubicación capturada. Pega un link de Google Maps primero." });

        var result = await _poiProximityService.AnalizarAsync(lead.Latitude.Value, lead.Longitude.Value, cancellationToken);
        return Ok(result);
    }

    // GET /api/leads/{id}/evaluaciones — "cumple mínimos" breakdown per active Cadena, computed
    // live from the lead's current ficha fields (see EvaluacionCadenasService). The admin panel
    // calls this on demand (not on every List() row) since it's one query per active Cadena.
    [HttpGet("{id:guid}/evaluaciones")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<List<EvaluacionCadenaDto>>> Evaluaciones(Guid id, CancellationToken cancellationToken)
    {
        var exists = await _db.Leads.AsNoTracking().AnyAsync(l => l.Id == id, cancellationToken);
        if (!exists) return NotFound();

        var evaluaciones = await _evaluacionCadenasService.EvaluarAsync(id, cancellationToken);
        return Ok(evaluaciones);
    }

    // Shared by Create and Update above — List's own mapping stays a separate inline Select
    // (an EF LINQ-to-SQL projection can't call an arbitrary C# method), but these two run after
    // the entity is already loaded in memory, so there's no reason to repeat the field list twice.
    private static LeadDto ToDto(Lead lead) => new()
    {
        Id = lead.Id,
        CreatedAt = lead.CreatedAt,
        Name = lead.Name,
        Phone = lead.Phone,
        Email = lead.Email,
        Location = lead.Location,
        LotSizeSqm = lead.LotSizeSqm,
        AskingPrice = lead.AskingPrice,
        Notes = lead.Notes,
        Status = lead.Status,
        InternalNotes = lead.InternalNotes,
        DiscardReason = lead.DiscardReason,
        UpdatedAt = lead.UpdatedAt,
        FrenteM = lead.FrenteM,
        FondoM = lead.FondoM,
        EsEsquina = lead.EsEsquina,
        NumVialidadesPrincipales = lead.NumVialidadesPrincipales,
        Regimen = lead.Regimen?.ToString(),
        LibreGravamen = lead.LibreGravamen,
        UsoSueloCompatible = lead.UsoSueloCompatible,
        CallePavimentada = lead.CallePavimentada,
        Latitude = lead.Latitude,
        Longitude = lead.Longitude
    };

    private static string StripControlCharacters(string value) =>
        new(value.Where(c => !char.IsControl(c)).ToArray());
}
