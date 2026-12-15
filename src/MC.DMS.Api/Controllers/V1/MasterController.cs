using MC.DMS.Domain.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Controller for fetching master data via SP_Form_Data.
/// </summary>
[ApiController]
[Route("api/v1/master")]
[Authorize]
public class MasterController : ControllerBase
{
    private readonly IMasterRepository _masterRepository;
    private readonly ILogger<MasterController> _logger;

    public MasterController(IMasterRepository masterRepository, ILogger<MasterController> logger)
    {
        _masterRepository = masterRepository;
        _logger = logger;
    }

    /// <summary>
    /// Fetch master data options based on the provided mode (e.g., Category, FileType, Status, Roles).
    /// </summary>
    [HttpGet("{mode}")]
    [ProducesResponseType(typeof(IReadOnlyList<MasterDataRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetMasterData(string mode, [FromQuery] int? id, CancellationToken ct)
    {
        try
        {
            var result = await _masterRepository.GetMasterDataAsync(mode, id, ct);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to fetch master data for mode: {Mode}", mode);
            return Problem(
                detail: "An error occurred while fetching master data.",
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}
