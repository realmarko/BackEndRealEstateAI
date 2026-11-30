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
}

// PATCH /api/leads/{id} (Admin) — every field optional so the admin can move the status without
// retyping notes, or save a note without changing the status.
public class LeadUpdateDto
{
    public LeadStatus? Status { get; set; }
    [MaxLength(4000)] public string? InternalNotes { get; set; }
    [MaxLength(500)] public string? DiscardReason { get; set; }
}
