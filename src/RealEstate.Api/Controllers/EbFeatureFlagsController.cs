using Amazon.ElasticBeanstalk;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

// Admin-only — see EbFeatureFlagsService's own doc comment for why this only ever exposes a
// curated allowlist of boolean flags, never a free-form environment-variable editor.
[ApiController]
[Route("api/admin/eb-feature-flags")]
[Authorize(Roles = "Admin")]
public class EbFeatureFlagsController : ControllerBase
{
    private readonly IEbFeatureFlagsService _flags;
    private readonly ILogger<EbFeatureFlagsController> _logger;

    public EbFeatureFlagsController(IEbFeatureFlagsService flags, ILogger<EbFeatureFlagsController> logger)
    {
        _flags = flags;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<List<EbFeatureFlagDto>>> GetAll(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _flags.GetAllAsync(cancellationToken));
        }
        catch (AmazonElasticBeanstalkException ex)
        {
            _logger.LogError(ex, "Failed to read EB feature flags from AWS");
            return StatusCode(502, new { message = "No se pudo leer el estado actual desde AWS Elastic Beanstalk." });
        }
    }

    [HttpPut("{key}")]
    public async Task<IActionResult> SetFlag(string key, EbFeatureFlagUpdateDto dto, CancellationToken cancellationToken)
    {
        try
        {
            await _flags.SetFlagAsync(key, dto.Environment, dto.Value, cancellationToken);
            // UpdateEnvironment is async on AWS's side (the environment restarts to pick up the new
            // value) — the frontend tells the admin to expect ~1-2 min before it's actually in effect,
            // this response only confirms the request was accepted.
            return Accepted();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (AmazonElasticBeanstalkException ex)
        {
            _logger.LogError(ex, "Failed to update EB feature flag {Key} on {Environment}", key, dto.Environment);
            return StatusCode(502, new { message = "No se pudo aplicar el cambio en AWS Elastic Beanstalk." });
        }
    }
}
