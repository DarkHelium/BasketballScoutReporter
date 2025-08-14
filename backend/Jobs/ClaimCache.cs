using Domain;

namespace Jobs;

public class ClaimCache
{
    private readonly object _lock = new();
    private readonly Dictionary<int, ClaimsResult> _playerIdToClaims = new();

    public void SetClaims(int playerId, ClaimsResult claims)
    {
        lock (_lock)
        {
            _playerIdToClaims[playerId] = claims;
        }
    }

    public bool TryGetClaims(int playerId, out ClaimsResult result)
    {
        lock (_lock)
        {
            return _playerIdToClaims.TryGetValue(playerId, out result!);
        }
    }
}

public class ClaimsResult
{
    public List<FilmClaimDto> Strengths { get; set; } = new();
    public List<FilmClaimDto> Flaws { get; set; } = new();
    public List<FilmClaimDto> Tendencies { get; set; } = new();
    public List<FilmClaimDto> Defense { get; set; } = new();
}


