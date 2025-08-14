using YoutubeExplode.Videos;

namespace Jobs;

public class InMemorySourceStore
{
    private readonly object _lock = new();
    private int _nextId = 1;
    private readonly Dictionary<int, VideoId> _sourceIdToVideoId = new();

    public int AddOrGetSourceId(VideoId videoId)
    {
        lock (_lock)
        {
            var existing = _sourceIdToVideoId.FirstOrDefault(kv => kv.Value == videoId);
            if (!existing.Equals(default(KeyValuePair<int, VideoId>)))
            {
                return existing.Key;
            }

            var id = _nextId++;
            _sourceIdToVideoId[id] = videoId;
            return id;
        }
    }

    public void MapSource(int sourceId, VideoId videoId)
    {
        lock (_lock)
        {
            _sourceIdToVideoId[sourceId] = videoId;
        }
    }

    public bool TryGetVideoId(int sourceId, out VideoId videoId)
    {
        lock (_lock)
        {
            return _sourceIdToVideoId.TryGetValue(sourceId, out videoId!);
        }
    }
}


