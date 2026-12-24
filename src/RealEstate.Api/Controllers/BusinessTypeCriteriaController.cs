using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RealEstate.Api.Data;
using RealEstate.Api.Models.DTOs;

namespace RealEstate.Api.Controllers;

// Read-only for anyone (powers the viability-report explanations), Admin-editable at runtime —
// unlike LandUseCategoriesController's fixed catalog, these thresholds are explicitly provisional
// initial estimates (see BusinessTypeCriteria's own doc comment) meant to be tuned as real
// outcomes come in, without a deploy.
[ApiController]
[Route("api/business-type-criteria")]
public class BusinessTypeCriteriaController : ControllerBase
{
    private const string CacheKey = "business-type-criteria";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(1);

    private readonly ApplicationDbContext _db;
    private readonly IMemoryCache _cache;

    public BusinessTypeCriteriaController(ApplicationDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    [HttpGet]
    public async Task<ActionResult<List<BusinessTypeCriteriaDto>>> GetAll()
    {
        var criteria = await _cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            var rows = await _db.BusinessTypeCriteria.AsNoTracking().OrderBy(c => c.Id).ToListAsync();
            return rows.Select(ToDto).ToList();
        });

        return Ok(criteria);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<ActionResult<BusinessTypeCriteriaDto>> Update(int id, BusinessTypeCriteriaUpdateDto dto)
    {
        var criterion = await _db.BusinessTypeCriteria.FindAsync(id);
        if (criterion is null) return NotFound();
        if (dto.SaturationGoodMax > dto.SaturationModerateMax)
            return BadRequest(new { message = "El máximo de 'buena' no puede ser mayor que el de 'moderada'." });

        if (!string.IsNullOrWhiteSpace(dto.DisplayName)) criterion.DisplayName = dto.DisplayName;
        criterion.MinFrontageMeters = dto.MinFrontageMeters;
        criterion.MinLotSizeSqm = dto.MinLotSizeSqm;
        criterion.MaxLotSizeSqm = dto.MaxLotSizeSqm;
        criterion.PrefersCornerLot = dto.PrefersCornerLot;
        criterion.PrefersPrimaryRoadAccess = dto.PrefersPrimaryRoadAccess;
        criterion.RequiresPavedStreetAccess = dto.RequiresPavedStreetAccess;
        criterion.RequiresThroughTraffic = dto.RequiresThroughTraffic ?? criterion.RequiresThroughTraffic;
        criterion.PrefersHighTraffic = dto.PrefersHighTraffic;
        criterion.PopulationRadiusKm = dto.PopulationRadiusKm;
        criterion.MinPopulationInRadius = dto.MinPopulationInRadius;
        criterion.CompetitorExclusionRadiusMeters = dto.CompetitorExclusionRadiusMeters;
        criterion.MinCusRatio = dto.MinCusRatio;
        criterion.BenefitsFromNearbyResidentialGrowth = dto.BenefitsFromNearbyResidentialGrowth;
        criterion.AcceptableLandUseCategories = dto.AcceptableLandUseCategories;
        criterion.MinBuildingHeightMeters = dto.MinBuildingHeightMeters;
        criterion.MinParkingSpaces = dto.MinParkingSpaces;
        criterion.RequiresRegularShape = dto.RequiresRegularShape;
        criterion.AnchorCategoryKeys = dto.AnchorCategoryKeys;
        criterion.MinAnchorsNearby = dto.MinAnchorsNearby;
        criterion.HuffDistanceDecayExponentOverride = dto.HuffDistanceDecayExponentOverride;
        criterion.OwnBrandNames = dto.OwnBrandNames;
        criterion.Notes = dto.Notes;
        criterion.UsesGooglePlaces = dto.UsesGooglePlaces ?? criterion.UsesGooglePlaces;
        criterion.SaturationGoodMax = dto.SaturationGoodMax;
        criterion.SaturationModerateMax = dto.SaturationModerateMax;

        await _db.SaveChangesAsync();
        _cache.Remove(CacheKey);

        return Ok(ToDto(criterion));
    }

    private static BusinessTypeCriteriaDto ToDto(Models.Entities.BusinessTypeCriteria c) => new()
    {
        Id = c.Id,
        Key = c.Key,
        DisplayName = c.DisplayName,
        MinFrontageMeters = c.MinFrontageMeters,
        MinLotSizeSqm = c.MinLotSizeSqm,
        MaxLotSizeSqm = c.MaxLotSizeSqm,
        PrefersCornerLot = c.PrefersCornerLot,
        PrefersPrimaryRoadAccess = c.PrefersPrimaryRoadAccess,
        RequiresPavedStreetAccess = c.RequiresPavedStreetAccess,
        RequiresThroughTraffic = c.RequiresThroughTraffic,
        PrefersHighTraffic = c.PrefersHighTraffic,
        PopulationRadiusKm = c.PopulationRadiusKm,
        MinPopulationInRadius = c.MinPopulationInRadius,
        CompetitorExclusionRadiusMeters = c.CompetitorExclusionRadiusMeters,
        MinCusRatio = c.MinCusRatio,
        BenefitsFromNearbyResidentialGrowth = c.BenefitsFromNearbyResidentialGrowth,
        AcceptableLandUseCategories = c.AcceptableLandUseCategories,
        MinBuildingHeightMeters = c.MinBuildingHeightMeters,
        MinParkingSpaces = c.MinParkingSpaces,
        RequiresRegularShape = c.RequiresRegularShape,
        AnchorCategoryKeys = c.AnchorCategoryKeys,
        MinAnchorsNearby = c.MinAnchorsNearby,
        HuffDistanceDecayExponentOverride = c.HuffDistanceDecayExponentOverride,
        OwnBrandNames = c.OwnBrandNames,
        Notes = c.Notes,
        UsesGooglePlaces = c.UsesGooglePlaces,
        SaturationGoodMax = c.SaturationGoodMax,
        SaturationModerateMax = c.SaturationModerateMax
    };
}
