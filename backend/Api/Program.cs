using Domain;
using Infra;
using Jobs;
using Microsoft.EntityFrameworkCore;
using YoutubeExplode;
using YoutubeExplode.Search;
using YoutubeExplode.Videos;
using YoutubeExplode.Videos.ClosedCaptions;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();

// Add CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins("http://localhost:3000")
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});
builder.Services.AddOpenApi();

// EF Core (SQL Server) - basic connection string with TrustServerCertificate for dev
var connStr = builder.Configuration.GetConnectionString("DefaultConnection") ??
              "Server=localhost;Database=basketball;Trusted_Connection=False;User Id=sa;Password=Your_password123;TrustServerCertificate=True";
builder.Services.AddDbContext<AppDbContext>(opt => opt.UseSqlServer(connStr));

// Load .env from project root if present
try { DotNetEnv.Env.TraversePath().Load(); } catch { }

var builderExtra = WebApplication.CreateBuilder(args);

// ... services here ...
builder.Services.AddHttpClient<LlmClient>(client =>
{
    var baseUrl = builderExtra.Configuration["OPENAI_BASE_URL"] ?? "https://api.openai.com";
    client.BaseAddress = new Uri(baseUrl.TrimEnd('/'));   // avoid double /v1

    var apiKey = builderExtra.Configuration["OPENAI_API_KEY"];
    if (string.IsNullOrWhiteSpace(apiKey))
        throw new InvalidOperationException("OPENAI_API_KEY not set.");

    client.DefaultRequestHeaders.Authorization =
        new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
});

builder.Services.AddSingleton<PlayerSessionStore>();
builder.Services.AddSingleton<ClaimCache>();
builder.Services.AddScoped<TranscriptGrabJob>();
builder.Services.AddScoped<ExtractClaimsJob>();

// Minimal service stubs for now
builder.Services.AddScoped<ITranscriptService, TranscriptServiceStub>();
builder.Services.AddScoped<IClaimExtractionService, ClaimExtractionServiceStub>();
builder.Services.AddSingleton<Jobs.InMemorySourceStore>();
builder.Services.AddScoped<IFilmDiscoveryService, YouTubeDiscoveryService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Enable CORS
app.UseCors("AllowFrontend");

app.UseAuthorization();

app.MapControllers();

app.Run();

// --- Service stubs ---
class TranscriptServiceStub : ITranscriptService
{
    private readonly TranscriptGrabJob _job;
    public TranscriptServiceStub(TranscriptGrabJob job) => _job = job;
    
    public async Task EnqueueFetchAsync(int sourceId) 
    {
        // Simulate transcript extraction time
        await Task.Delay(3000);
        await _job.Run(sourceId);
    }
}

class ClaimExtractionServiceStub : IClaimExtractionService
{
    private readonly ExtractClaimsJob _job;
    public ClaimExtractionServiceStub(ExtractClaimsJob job) => _job = job;
    
    public async Task EnqueueExtractAsync(int playerId) 
    {
        // Simulate AI analysis time
        await Task.Delay(5000);
        await _job.Run(playerId);
    }
}

class YouTubeDiscoveryService : IFilmDiscoveryService
{
    private readonly Jobs.InMemorySourceStore _store;
    private readonly PlayerSessionStore _sessions;

    public YouTubeDiscoveryService(Jobs.InMemorySourceStore store, PlayerSessionStore sessions)
    {
        _store = store;
        _sessions = sessions;
    }

    public async Task<IReadOnlyList<FilmSourceDto>> DiscoverAsync(int playerId, string query, int max)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<FilmSourceDto>();
        }

        var enrichedQuery = $"{query} film study breakdown scouting";
        var youtube = new YoutubeClient();
        var results = new List<FilmSourceDto>();
        var sourceIds = new List<int>();

        await foreach (var videoSearch in youtube.Search.GetVideosAsync(enrichedQuery))
        {
            if (results.Count >= Math.Max(1, max)) break;

            try
            {
                // Fetch full video details for publish date and channel title
                var video = await youtube.Videos.GetAsync(videoSearch.Id);

                bool hasCaptions = false;
                try
                {
                    var manifest = await youtube.Videos.ClosedCaptions.GetManifestAsync(video.Id);
                    hasCaptions = manifest.Tracks.Any(t =>
                        t.Language.Code.StartsWith("en", StringComparison.OrdinalIgnoreCase) ||
                        t.Language.Name.StartsWith("English", StringComparison.OrdinalIgnoreCase));
                }
                catch
                {
                    // ignore
                }

                var assignedId = _store.AddOrGetSourceId(video.Id);
                _store.MapSource(assignedId, video.Id);
                sourceIds.Add(assignedId);

                results.Add(new FilmSourceDto(
                    SourceId: assignedId,
                    Url: video.Url,
                    Title: video.Title,
                    Channel: video.Author.ChannelTitle,
                    PublishedAt: video.UploadDate.DateTime,
                    HasCaptions: hasCaptions,
                    Status: "new"
                ));
            }
            catch
            {
                // skip item
            }
        }

        // Record discovery for this player for later transcript/analysis steps
        _sessions.RecordDiscovery(playerId, query, sourceIds);
        return results;
    }
}

// Removed local InMemorySourceStore; using Jobs.InMemorySourceStore registered in DI
