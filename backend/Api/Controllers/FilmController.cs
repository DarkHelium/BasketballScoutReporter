using Domain;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route("api/film")]
public class FilmController : ControllerBase
{
    private readonly IFilmDiscoveryService _discovery;
    private readonly ITranscriptService _transcripts;
    private readonly IClaimExtractionService _claims;
    private readonly Jobs.ClaimCache _cache;

    public FilmController(
        IFilmDiscoveryService discovery,
        ITranscriptService transcripts,
        IClaimExtractionService claims,
        Jobs.ClaimCache cache)
    {
        _discovery = discovery;
        _transcripts = transcripts;
        _claims = claims;
        _cache = cache;
    }

    [HttpPost("sources/discover")]
    public async Task<ActionResult<IReadOnlyList<FilmSourceDto>>> Discover([FromBody] DiscoverRequest body)
    {
        var list = await _discovery.DiscoverAsync(body.PlayerId, body.Query ?? string.Empty, body.Max ?? 5);
        return Ok(list);
    }

    [HttpPost("sources/{id}/fetch-transcript")]
    public async Task<IActionResult> FetchTranscript([FromRoute] int id)
    {
        await _transcripts.EnqueueFetchAsync(id);
        return Accepted();
    }

    [HttpPost("claims/extract")]
    public async Task<IActionResult> ExtractClaims([FromBody] ExtractRequest body)
    {
        await _claims.EnqueueExtractAsync(body.PlayerId);
        return Accepted();
    }

    [HttpGet("claims")]
    public async Task<ActionResult<object>> GetClaims([FromQuery] int playerId)
    {
        if (_cache.TryGetClaims(playerId, out var claims))
        {
            return Ok(new {
                strengths = claims.Strengths,
                flaws = claims.Flaws,
                tendencies = claims.Tendencies,
                defense = claims.Defense
            });
        }
        return Ok(new { strengths = Array.Empty<object>(), flaws = Array.Empty<object>(), tendencies = Array.Empty<object>(), defense = Array.Empty<object>() });
    }
}

public record DiscoverRequest(int PlayerId, string? Query, int? Max);
public record ExtractRequest(int PlayerId);


