using System.ComponentModel.DataAnnotations;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Models.DTOs;

// POST /api/leads/sellers — LotSizeSqm/AskingPrice are optional (the form offers a "no sé"
// option for each, never a fabricated estimate).
public class SellerLeadCreateDto
{
    [Required, MaxLength(200)] public string Name { get; set; } = string.Empty;
    [Required, MaxLength(30)] public string Phone { get; set; } = string.Empty;
    [EmailAddress, MaxLength(320)] public string? Email { get; set; }
    [Required, MaxLength(300)] public string Location { get; set; } = string.Empty;
    [Range(0, 100_000_000)] public decimal? LotSizeSqm { get; set; }
    [Range(0, 1_000_000_000)] public decimal? AskingPrice { get; set; }
    [MaxLength(2000)] public string? Notes { get; set; }
}

// GET /api/leads (Admin) — one row per captured seller lead, for the CRM list.
public class LeadDto
{
    public Guid Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Location { get; set; } = string.Empty;
    public decimal? LotSizeSqm { get; set; }
    public decimal? AskingPrice { get; set; }
    public string? Notes { get; set; }
    public LeadStatus Status { get; set; }
    public string? InternalNotes { get; set; }
    public string? DiscardReason { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // "Ficha" fields — see Lead's own doc comment. Null until an admin fills them in.
    public decimal? FrenteM { get; set; }
    public decimal? FondoM { get; set; }
    public bool? EsEsquina { get; set; }
    public int? NumVialidadesPrincipales { get; set; }
    // String, not the LandTenureType enum directly — same convention as ListingDto.LandTenure:
    // LandTenureType has no JsonConverter (it's shared with Listing, whose own wire format this
    // must not change), so a response DTO exposes it as a name via .ToString(), while the request
    // DTO below keeps the raw enum/number the frontend's own TO_NUMBER map already sends.
    public string? Regimen { get; set; }
    public bool? LibreGravamen { get; set; }
    public bool? UsoSueloCompatible { get; set; }
}

// PATCH /api/leads/{id} (Admin) — every field optional so the admin can move the status without
// retyping notes, or save a note without changing the status. The ficha fields below follow the
// same "whole-form save" contract as Status/InternalNotes/DiscardReason — see LeadsController.
public class LeadUpdateDto
{
    public LeadStatus? Status { get; set; }
    [MaxLength(4000)] public string? InternalNotes { get; set; }
    [MaxLength(500)] public string? DiscardReason { get; set; }

    [Range(0, 100_000_000)] public decimal? LotSizeSqm { get; set; }
    [Range(0, 10_000)] public decimal? FrenteM { get; set; }
    [Range(0, 10_000)] public decimal? FondoM { get; set; }
    public bool? EsEsquina { get; set; }
    [Range(0, 20)] public int? NumVialidadesPrincipales { get; set; }
    public LandTenureType? Regimen { get; set; }
    public bool? LibreGravamen { get; set; }
    public bool? UsoSueloCompatible { get; set; }
}
