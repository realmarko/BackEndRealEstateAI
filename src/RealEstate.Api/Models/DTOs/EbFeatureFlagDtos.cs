namespace RealEstate.Api.Models.DTOs;

public record EbFeatureFlagDto(string Key, string Label, string Description, bool DevValue, bool ProdValue);

public record EbFeatureFlagUpdateDto(string Environment, bool Value);
