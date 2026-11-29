using System.ComponentModel.DataAnnotations;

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
