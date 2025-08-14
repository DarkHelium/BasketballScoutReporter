using Microsoft.EntityFrameworkCore;

namespace Infra;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<FilmSource> FilmSources => Set<FilmSource>();
    public DbSet<FilmTranscriptSegment> FilmTranscriptSegments => Set<FilmTranscriptSegment>();
    public DbSet<FilmClaim> FilmClaims => Set<FilmClaim>();
    public DbSet<FilmClaimEvidence> FilmClaimEvidence => Set<FilmClaimEvidence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FilmTranscriptSegment>()
            .HasIndex(s => new { s.SourceId, s.IdxInSource })
            .HasDatabaseName("IX_segments_source_idx");

        modelBuilder.Entity<FilmClaimEvidence>()
            .HasKey(e => new { e.ClaimId, e.SourceId, e.TStartMs });
    }
}

public class FilmSource
{
    public int SourceId { get; set; }
    public string Url { get; set; } = string.Empty;
    public string Platform { get; set; } = "youtube";
    public string ExternalId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Channel { get; set; }
    public DateTime? PublishedAt { get; set; }
    public int? DurationSeconds { get; set; }
    public bool HasCaptions { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "new"; // new|queued|processed|error
}

public class FilmTranscriptSegment
{
    public long SegmentId { get; set; }
    public int SourceId { get; set; }
    public int TStartMs { get; set; }
    public int TEndMs { get; set; }
    public string Lang { get; set; } = "en";
    public string Text { get; set; } = string.Empty;
    public bool IsAutoCaption { get; set; }
    public int IdxInSource { get; set; }
}

public class FilmClaim
{
    public long ClaimId { get; set; }
    public int PlayerId { get; set; }
    public string ClaimType { get; set; } = string.Empty; // strength|flaw|tendency|defense
    public string Label { get; set; } = string.Empty;
    public string? Rationale { get; set; }
    public byte Confidence { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class FilmClaimEvidence
{
    public long ClaimId { get; set; }
    public int SourceId { get; set; }
    public int TStartMs { get; set; }
    public int TEndMs { get; set; }
    public string? Quote { get; set; }
}
