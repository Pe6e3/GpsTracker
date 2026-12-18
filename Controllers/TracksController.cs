using System.Security.Claims;
using GpsTcpProxy.Models;
using GpsTcpProxy.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GpsTcpProxy.Controllers;

[ApiController]
[Authorize]
[Route("api/tracks")]
public sealed class TracksController : ControllerBase
{
    private readonly TrackQueryService _trackQueryService;

    public TracksController(TrackQueryService trackQueryService)
    {
        _trackQueryService = trackQueryService;
    }

    [HttpGet("algorithms")]
    public ActionResult<TrackAlgorithmsResponse> GetAlgorithms()
    {
        return Ok(new TrackAlgorithmsResponse
        {
            DefaultAlgorithm = TrackAlgorithmProfiles.DefaultId,
            Algorithms = TrackAlgorithmProfiles.List()
        });
    }

    [HttpGet("{deviceId}")]
    public ActionResult<TrackResponse> GetTrack(
        string deviceId,
        [FromQuery] string? from,
        [FromQuery] string? to,
        [FromQuery] bool raw = false,
        [FromQuery] string? algorithm = null)
    {
        if (!DeviceRegistry.Exists(deviceId))
            return NotFound(new { message = "Устройство не найдено" });

        var username = User.FindFirstValue(ClaimTypes.Name);
        if (!UserRegistry.CanAccessDevice(username, deviceId))
            return NotFound(new { message = "Устройство не найдено" });

        if (!string.IsNullOrWhiteSpace(algorithm) &&
            !raw &&
            !TrackAlgorithmProfiles.IsKnown(algorithm))
            return BadRequest(new { message = $"Неизвестный алгоритм: {algorithm}" });

        try
        {
            var track = _trackQueryService.GetTrack(deviceId, from, to, raw, algorithm);
            if (track == null)
                return NotFound(new { message = "Устройство не найдено" });

            return Ok(track);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            TrafficLogger.LogInfo(
                $"[API ERROR] GET /api/tracks/{deviceId}?from={from}&to={to}&raw={raw}&algorithm={algorithm} → 500 {ex.GetType().Name}: {ex.Message}");

            return StatusCode(500, new { message = "Ошибка построения трека" });
        }
    }
}
