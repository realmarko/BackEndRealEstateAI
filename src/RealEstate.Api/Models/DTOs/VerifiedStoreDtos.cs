using System.ComponentModel.DataAnnotations;

namespace RealEstate.Api.Models.DTOs;

public record SaveVerifiedStoreDto(
    [Required, StringLength(100)] string ChainTerm,
    [StringLength(150)] string? Name,
    [Required] double? Lat,
    [Required] double? Lng,
    [Required, StringLength(200)] string Source,
    [Required] DateOnly? VerifiedOn);

public record VerifiedStoreDto(
    Guid Id,
    string ChainTerm,
    string? Name,
    double Lat,
    double Lng,
    string Source,
    DateOnly VerifiedOn,
    DateTime? SentToProdAt = null);

public record VerifiableChainDto(string Term, string Label);
