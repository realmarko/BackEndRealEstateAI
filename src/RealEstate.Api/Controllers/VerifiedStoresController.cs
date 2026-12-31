using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

[ApiController]
[Route("api/admin/verified-stores")]
[Authorize(Roles = "Admin")]
public class VerifiedStoresController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;

    public VerifiedStoresController(ApplicationDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    [HttpGet]
    public async Task<ActionResult<List<VerifiedStoreDto>>> List(CancellationToken cancellationToken) =>
        Ok(await _db.VerifiedStores.AsNoTracking()
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new VerifiedStoreDto(s.Id, s.ChainTerm, s.Name, s.Latitude, s.Longitude, s.Source, s.VerifiedOn))
            .ToListAsync(cancellationToken));

    // The chains a store can be filed under: those of the giros that count competitors.
    [HttpGet("chains")]
    public async Task<ActionResult<List<VerifiableChainDto>>> Chains(CancellationToken cancellationToken)
    {
        var giros = await _db.BusinessTypeCriteria.AsNoTracking()
            .Where(c => c.CompetitorExclusionRadiusMeters != null)
            .Select(c => new { c.DenueSearchTerm, c.DisplayName })
            .ToListAsync(cancellationToken);

        return Ok(giros
            .GroupBy(g => g.DenueSearchTerm)
            .Select(g => new VerifiableChainDto(g.Key, g.First().DisplayName))
            .OrderBy(c => c.Label)
            .ToList());
    }

    [HttpPost]
    public async Task<ActionResult<VerifiedStoreDto>> Create(SaveVerifiedStoreDto dto, CancellationToken cancellationToken)
    {
        var lat = dto.Lat!.Value;
        var lng = dto.Lng!.Value;
        var latLngError = GeoValidation.ValidateLatLng(lat, lng);
        if (latLngError is not null) return BadRequest(new { message = latLngError });
        if (string.IsNullOrWhiteSpace(dto.Source)) return BadRequest(new { message = "Source is required." });
        if (dto.VerifiedOn!.Value > DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime.AddHours(-6))) return BadRequest(new { message = "VerifiedOn cannot be in the future." });
        if (!await _db.BusinessTypeCriteria.AnyAsync(c => c.DenueSearchTerm == dto.ChainTerm, cancellationToken))
            return BadRequest(new { message = "Unknown chain." });

        var sameChain = await _db.VerifiedStores.AsNoTracking().Where(s => s.ChainTerm == dto.ChainTerm).ToListAsync(cancellationToken);
        if (sameChain.Any(s => GeoFactory.DistanceMeters(lat, lng, s.Latitude, s.Longitude) <= 80))
            return Conflict(new { message = "There is already a verified store of this chain at this point." });

        var store = new VerifiedStore
        {
            ChainTerm = dto.ChainTerm,
            Name = string.IsNullOrWhiteSpace(dto.Name) ? null : dto.Name.Trim(),
            Latitude = lat,
            Longitude = lng,
            Source = dto.Source.Trim(),
            VerifiedOn = dto.VerifiedOn.Value
        };
        _db.VerifiedStores.Add(store);
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new VerifiedStoreDto(store.Id, store.ChainTerm, store.Name, store.Latitude, store.Longitude, store.Source, store.VerifiedOn));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var deleted = await _db.VerifiedStores.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken);
        return deleted == 0 ? NotFound() : NoContent();
    }
}
