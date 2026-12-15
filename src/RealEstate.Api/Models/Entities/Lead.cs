namespace RealEstate.Api.Models.Entities;

// A seller lead submitted anonymously from the "Vende tu terreno a cadenas comerciales" landing
// page (LeadsController.CreateSellerLead) — unlike Inquiry, there's no existing Listing/Owner
// record to attach this to, so it's persisted on its own (the admin notification email can fail
// silently without losing the submission, same reasoning as Inquiry.IsOwnerContactNotification).
// Also this business's own CRM record from that point on — see Status/InternalNotes/DiscardReason
// below, tracking the lead through the seller funnel described in the business plan (contacto ->
// ficha completa -> cumple mínimos -> exclusiva -> dossier -> cierre).
public class Lead
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }

    // Free-text location (colonia/municipio) — this form has no map picker, unlike
    // ListingsController's own address flow.
    public string Location { get; set; } = string.Empty;

    // Both null when the owner picked "no sé" — never a fabricated/estimated number.
    public decimal? LotSizeSqm { get; set; }
    public decimal? AskingPrice { get; set; }

    public string? Notes { get; set; }

    // CRM tracking added on top of the original anonymous submission above — Status/InternalNotes/
    // DiscardReason are admin-only (LeadsController's own Admin-gated endpoints), never writable
    // from the public sell-land form. UpdatedAt only reflects a status/notes edit, not the
    // original submission (CreatedAt already covers that).
    public LeadStatus Status { get; set; } = LeadStatus.Nuevo;
    // The admin's own working notes (call attempts, dates, what was agreed) — kept separate from
    // the submitter's own free-text Notes above so an edit here never overwrites what the owner
    // actually wrote when they submitted the form.
    public string? InternalNotes { get; set; }
    // Only meaningful once Status is Descartado — free text (ejidal, sin esquina, precio fuera de
    // rango, ...) rather than a closed catalog, since the real reasons this business rejects a
    // lead haven't been validated yet (see the business plan's own "hipótesis a validar").
    public string? DiscardReason { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // "Ficha" measurement/legal fields from spec-tecnica-captacion-cadenas.md's ficha_captacion —
    // kept on this same Lead row rather than a separate ficha_captacion table (that spec's own
    // richer model, ~30 columns, is overkill before this business has validated which of its
    // fields actually matter) and admin-only, same as Status/InternalNotes above: null until an
    // admin fills them in while reviewing a lead, never collected from the public sell-land form
    // yet. Only the subset EvaluacionCadenasService's seeded criteria actually evaluate — not
    // every code in the spec's own catalog (servicios, topografía, predial, etc. aren't captured
    // here yet; adding one later is just a new nullable column, not a migration of this table).
    public decimal? FrenteM { get; set; }
    public decimal? FondoM { get; set; }
    public bool? EsEsquina { get; set; }
    public int? NumVialidadesPrincipales { get; set; }
    public LandTenureType? Regimen { get; set; }
    public bool? LibreGravamen { get; set; }
    public bool? UsoSueloCompatible { get; set; }
    public bool? CallePavimentada { get; set; }

    // Set by the admin pasting a Google Maps link into the ficha panel (LeadsController.SetLocation,
    // resolved via IGoogleMapsLinkResolverService — same resolver ListingDraftParsingService already
    // uses) — null until then, since this lead's own public form has no map picker (see Location's
    // own comment). Needed for PoiProximityService's "qué hay cerca" radius search; unlike Listing's
    // Latitude/Longitude, there's no GENERATED geography column here — a one-off per-lead lookup
    // never needs the GIST index that powers Listing's map-viewport queries.
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}
