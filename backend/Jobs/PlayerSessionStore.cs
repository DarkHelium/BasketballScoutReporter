namespace Jobs;

public class PlayerSessionStore
{
    private readonly object _lock = new();
    private readonly Dictionary<int, HashSet<int>> _playerIdToSourceIds = new();
    private readonly Dictionary<int, string> _playerIdToName = new();

    public void RecordDiscovery(int playerId, string playerName, IEnumerable<int> sourceIds)
    {
        lock (_lock)
        {
            if (!_playerIdToSourceIds.TryGetValue(playerId, out var set))
            {
                set = new HashSet<int>();
                _playerIdToSourceIds[playerId] = set;
            }
            foreach (var id in sourceIds) set.Add(id);
            _playerIdToName[playerId] = playerName;
        }
    }

    public IReadOnlyCollection<int> GetSourcesForPlayer(int playerId)
    {
        lock (_lock)
        {
            return _playerIdToSourceIds.TryGetValue(playerId, out var set)
                ? set.ToArray()
                : Array.Empty<int>();
        }
    }

    public string GetPlayerName(int playerId, string fallback = "Player")
    {
        lock (_lock)
        {
            return _playerIdToName.TryGetValue(playerId, out var name) ? name : fallback;
        }
    }
}


