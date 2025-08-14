using System;

namespace Domain;

public record FilmSourceDto(
    int SourceId,
    string Url,
    string Title,
    string? Channel,
    DateTime? PublishedAt,
    bool HasCaptions,
    string Status);

public record FilmClaimDto(
    long ClaimId,
    string Type,
    string Label,
    string? Rationale,
    int Confidence);

public record EvidenceDto(
    long ClaimId,
    int SourceId,
    int TStartMs,
    int TEndMs,
    string Quote,
    string UrlWithTs);

public record TranscriptChunk(
    int SourceId,
    int TStartMs,
    int TEndMs,
    string Text);

public interface IFilmDiscoveryService
{
    System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<FilmSourceDto>> DiscoverAsync(
        int playerId,
        string query,
        int max);
}

public interface ITranscriptService
{
    System.Threading.Tasks.Task EnqueueFetchAsync(int sourceId);
}

public interface IClaimExtractionService
{
    System.Threading.Tasks.Task EnqueueExtractAsync(int playerId);
}


