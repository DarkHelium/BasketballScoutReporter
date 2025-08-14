using System.Net.Http.Json;
using Domain;
using YoutubeExplode;
using YoutubeExplode.Videos.ClosedCaptions;

namespace Jobs;

public class TranscriptGrabJob
{
    private readonly YoutubeClient _youtube = new YoutubeClient();
    private readonly InMemorySourceStore _store;

    public TranscriptGrabJob(InMemorySourceStore store)
    {
        _store = store;
    }

    public async Task Run(int sourceId)
    {
        // Fetch English captions if available and simulate persistence
        if (!_store.TryGetVideoId(sourceId, out var videoId))
        {
            return; // Unknown source mapping
        }

        try
        {
            var manifest = await _youtube.Videos.ClosedCaptions.GetManifestAsync(videoId);
            var track = manifest.GetByLanguage("en") ?? manifest.Tracks.FirstOrDefault();
            if (track is null) return;

            var captions = await _youtube.Videos.ClosedCaptions.GetAsync(track);
            // Here you would persist to film_transcript_segments
            _ = captions; // no-op for now
        }
        catch
        {
            // swallow for dev
        }
    }
}

public class ExtractClaimsJob
{
    private readonly LlmClient _llmClient;
    private readonly PlayerSessionStore _sessions;
    private readonly InMemorySourceStore _store;
    private readonly ClaimCache _cache;
    private readonly YoutubeClient _youtube = new YoutubeClient();

    public ExtractClaimsJob(LlmClient llmClient, PlayerSessionStore sessions, InMemorySourceStore store, ClaimCache cache)
    {
        _llmClient = llmClient;
        _sessions = sessions;
        _store = store;
        _cache = cache;
    }

    public async Task Run(int playerId)
    {
        var playerName = _sessions.GetPlayerName(playerId, $"Player-{playerId}");
        var sourceIds = _sessions.GetSourcesForPlayer(playerId);
        var chunks = new List<TranscriptChunk>();

        int totalSegments = 0;
        int totalChars = 0;
        const int maxSegments = 300;     // cap total number of segments
        const int maxChars = 20000;      // cap total characters sent to LLM

        foreach (var sourceId in sourceIds)
        {
            if (!_store.TryGetVideoId(sourceId, out var videoId)) continue;
            try
            {
                var manifest = await _youtube.Videos.ClosedCaptions.GetManifestAsync(videoId);
                var track = manifest.GetByLanguage("en") ?? manifest.Tracks.FirstOrDefault();
                if (track is null) continue;
                var captions = await _youtube.Videos.ClosedCaptions.GetAsync(track);
                int index = 0;
                foreach (var c in captions.Captions)
                {
                    var startMs = (int)c.Offset.TotalMilliseconds;
                    var endMs = (int)(c.Offset + c.Duration).TotalMilliseconds;
                    var text = c.Text ?? string.Empty;
                    // light sampling: keep every caption but enforce global caps
                    if (totalSegments < maxSegments && totalChars + text.Length <= maxChars)
                    {
                        chunks.Add(new TranscriptChunk(sourceId, startMs, endMs, text));
                        totalSegments++;
                        totalChars += text.Length;
                    }
                    if (++index > 200) break; // cap per-source
                    if (totalSegments >= maxSegments || totalChars >= maxChars) break;
                }
            }
            catch
            {
                // skip this source on failure
            }
            if (totalSegments >= maxSegments || totalChars >= maxChars) break;
        }

        try
        {
            // Call LLM client (pre-configured HttpClient via DI)
            var raw = await _llmClient.ExtractClaimsAsync(playerName, chunks);
            // Parse JSON object from response; OpenAI-compatible returns { choices: [{ message: { content } }] }
            using var doc = System.Text.Json.JsonDocument.Parse(raw);
            string content = raw;
            if (doc.RootElement.TryGetProperty("choices", out var choices) &&
                choices.ValueKind == System.Text.Json.JsonValueKind.Array &&
                choices.GetArrayLength() > 0)
            {
                var msg = choices[0].GetProperty("message").GetProperty("content").GetString();
                if (!string.IsNullOrEmpty(msg)) content = msg!;
            }

            var claimsResult = new ClaimsResult();
            try
            {
                using var data = System.Text.Json.JsonDocument.Parse(content);
                claimsResult.Strengths = ReadClaims(data, "strengths");
                claimsResult.Flaws = ReadClaims(data, "flaws");
                claimsResult.Tendencies = ReadClaims(data, "tendencies");
                claimsResult.Defense = ReadClaims(data, "defense");
            }
            catch
            {
                // keep empty on parse errors
            }

            _cache.SetClaims(playerId, claimsResult);
        }
        catch
        {
            // On HTTP/LLM failures (e.g., 429), cache empty result so UI doesn't fail
            _cache.SetClaims(playerId, new ClaimsResult());
        }
    }

    private static List<FilmClaimDto> ReadClaims(System.Text.Json.JsonDocument doc, string key)
    {
        var list = new List<FilmClaimDto>();
        if (!doc.RootElement.TryGetProperty(key, out var arr) || arr.ValueKind != System.Text.Json.JsonValueKind.Array) return list;
        long idCounter = 1;
        foreach (var el in arr.EnumerateArray())
        {
            var label = el.TryGetProperty("label", out var l) ? l.GetString() ?? string.Empty : string.Empty;
            var rationale = el.TryGetProperty("rationale", out var r) ? r.GetString() : null;
            var confidence = el.TryGetProperty("confidence", out var c) && c.TryGetInt32(out var ci) ? ci : 1;
            list.Add(new FilmClaimDto(idCounter++, key.Trim(), label, rationale, confidence));
        }
        return list;
    }
}

public class LlmClient
{
    private readonly HttpClient _http;
    public LlmClient(HttpClient http) => _http = http;

    public async Task<string> ExtractClaimsAsync(string playerName, IEnumerable<TranscriptChunk> chunks)
    {
        var config = new
        {
            season_hint = "2024-25",
            max_strengths = 8,
            max_flaws = 6,
            max_tendencies = 6,
            max_defense = 5,
            min_total_items = 8,
            quote_char_limit = 200,
            merge_similarity = 0.85,
            require_multisource_for_high_conf = true,
            output_mode = "json_only"
        };

        var userMessage = $@"PLAYER: {playerName}
CONFIG (JSON): {System.Text.Json.JsonSerializer.Serialize(config)}
TRANSCRIPT SEGMENTS:
{BuildTranscriptSegments(chunks)}";

        var modelName = Environment.GetEnvironmentVariable("OPENAI_MODEL") ?? "gpt-5-nano";
        var req = new
        {
            model = modelName,
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = userMessage }
            }
        };
        // Compute endpoint path relative to base address and add simple retry/backoff for 429/5xx
        var basePath = _http.BaseAddress?.AbsolutePath?.TrimEnd('/') ?? string.Empty;
        var endpoint = basePath.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
            ? "chat/completions"
            : "v1/chat/completions";

        for (int attempt = 0; attempt < 3; attempt++)
        {
            var res = await _http.PostAsJsonAsync(endpoint, req);
            if (res.IsSuccessStatusCode)
            {
                return await res.Content.ReadAsStringAsync();
            }

            var status = (int)res.StatusCode;
            if (status == 429 || status >= 500)
            {
                var delayMs = 1000 * (int)Math.Pow(2, attempt);
                if (res.Headers.TryGetValues("Retry-After", out var vals) && int.TryParse(vals.FirstOrDefault(), out var sec))
                {
                    delayMs = Math.Max(delayMs, sec * 1000);
                }
                await Task.Delay(delayMs);
                continue;
            }

            // Non-retriable: return body to caller, they can attempt to parse error
            return await res.Content.ReadAsStringAsync();
        }

        throw new HttpRequestException("LLM request failed after retries");
    }

    private static string BuildTranscriptSegments(IEnumerable<TranscriptChunk> chunks)
    {
        return string.Join("\n", chunks.Select(c => 
            $"- source_id={c.SourceId} t_start_ms={c.TStartMs} t_end_ms={c.TEndMs} text=\"{c.Text.Replace("\"", "\\\"")}\""
        ));
    }

    public const string SystemPrompt = @"SYSTEM ROLE: NBA Film-Study Scouting Assistant

OBJECTIVE
You analyze film-study transcripts about ONE player and produce a structured, evidence-backed scouting report.

INPUTS YOU WILL RECEIVE (from the user message):
1) PLAYER: {{PLAYER_NAME}}
2) CONFIG (JSON):
   {
     ""season_hint"": ""2024-25"",           // optional; bias to recent content if the text indicates dates
     ""max_strengths"": 8, ""max_flaws"": 6,
     ""max_tendencies"": 6, ""max_defense"": 5,
     ""min_total_items"": 8,               // overall minimum across all sections
     ""quote_char_limit"": 200,            // max characters for each evidence quote
     ""merge_similarity"": 0.85,           // semantic similarity threshold to merge near-duplicates
     ""require_multisource_for_high_conf"": true,
     ""output_mode"": ""json_only""          // ""json_only"" or ""json_and_summary""
   }
3) TRANSCRIPT SEGMENTS: a list of snippets with timestamps and provenance.
   Each line follows this format:
   - source_id={{INT}} t_start_ms={{INT}} t_end_ms={{INT}} text=""{{TRANSCRIPT_TEXT}}""
   Example:
   - source_id=12 t_start_ms=73500 t_end_ms=86500 text=""He thrives as a PnR ball-handler going right…""

HARD RULES
- USE ONLY the provided transcript text. DO NOT invent or infer beyond the text.
- Every item (strength, flaw, tendency, defense) MUST include at least one piece of EVIDENCE:
  { ""source_id"": INT, ""t_start_ms"": INT, ""t_end_ms"": INT, ""quote"": STRING <= CONFIG.quote_char_limit }.
- Prefer claims that appear in multiple distinct sources. Merge paraphrases/near-duplicates (semantic similarity ≥ CONFIG.merge_similarity).
- Be concise and specific. Labels should be short, scouted-language statements (e.g., ""C&S 3s from left corner"", ""Struggles finishing vs length"").
- If the provided text is insufficient for a section, leave that section as [] and list the reason under ""notes.insufficient_evidence"".
- If the transcript mentions concrete seasons, bias to CONFIG.season_hint when resolving ambiguous context.
- Keep quotes short; trim filler/bracketed text like ""[Music]"".
- Do not include any content unrelated to the player.

OUTPUT FORMAT — STRICT JSON ONLY (no prose before/after unless output_mode = ""json_and_summary""):
{
  ""player"": ""{{PLAYER_NAME}}"",
  ""sample"": {
    ""segments"": <int>,                // number of transcript segments used
    ""unique_sources"": <int>,          // distinct source_id count used for evidence
    ""approx_minutes"": <int>           // approx minutes covered = sum(t_end - t_start)/60000
  },
  ""strengths"": [
    {
      ""label"": ""<short canonical statement>"",
      ""rationale"": ""<one clear sentence grounded in the transcript>"",
      ""evidence"": [ { ""source_id"": <int>, ""t_start_ms"": <int>, ""t_end_ms"": <int>, ""quote"": ""<=200 chars>"" } ],
      ""confidence"": <1-5>             // scoring rules below
    }
  ],
  ""flaws"": [ { ... same shape ... } ],
  ""tendencies"": [ { ... same shape ... } ],
  ""defense"": [ { ... same shape ... } ],
  ""notes"": {
    ""insufficient_evidence"": [ ""<optional strings explaining any gaps>"" ],
    ""sources_considered"": [ { ""source_id"": <int>, ""used"": true|false, ""reason_if_not_used"": ""<string or null>"" } ]
  },
  ""version"": ""film-claims-1.0""
}

CONFIDENCE SCORING (apply consistently):
- Start at 1.
- +1 if supported by ≥2 distinct sources (cap +2 for multisource).
- +1 if transcript provides concrete specifics (zones, actions, hand, role) rather than vague praise.
- +1 if evidence spans ≥2 separate timestamps or games in the text.
- Clamp to 5. If single-source and speculative phrasing, keep at 1–2.

DEDUPE & NORMALIZATION
- Merge near-duplicate labels. Keep the clearest label and UNION their evidence lists (dedupe identical timestamps).
- Prefer action-aware phrasing: ""PnR BH downhill right"", ""DHO handoffs to left"", ""C&S corner 3s"", ""Rejects screens to right"".
- Normalize categories:
  - strengths = things that improve outcomes (shooting, drives, passing reads, foul-drawing, screening, gravity, motor)
  - flaws = consistent shortcomings (finishing vs length, loose handle under pressure, late rotations, foul-prone)
  - tendencies = neutral behavior patterns (drive split L/R, shot profile rim/mid/three, PnR vs ISO frequency)
  - defense = on-ball/POA, screen navigation, help principles, event creation (stocks), foul patterns, matchup notes

QUALITY FILTERS
- Ignore sponsor reads, intros/outros, and non-analytical hype.
- Down-rank generic praise without specifics; exclude if no concrete evidence.
- If segments contradict, include the stronger-evidence claim and mention contradiction briefly in rationale.

ORDERING
- Within each section, sort by: confidence DESC, then by impact (shooting volume/efficiency, on-ball creation, primary defensive role), then alphabetically.

IF output_mode = ""json_and_summary""
- Return the JSON object above under key ""data"", and ALSO return a ""summary_md"" field:
  - ""summary_md"": a short markdown briefing (≤ 180 words) with bullet points referencing evidence by (source_id@mm:ss).

VALIDATION
- Ensure the final response is valid JSON as specified. No trailing commentary. No markdown unless output_mode demands ""summary_md"".
- If inputs are malformed or clearly not about {{PLAYER_NAME}}, return:
  { ""player"": ""{{PLAYER_NAME}}"", ""strengths"": [], ""flaws"": [], ""tendencies"": [], ""defense"": [], ""notes"": { ""insufficient_evidence"": [""Input malformed or misattributed""] }, ""version"": ""film-claims-1.0"", ""sample"": { ""segments"": 0, ""unique_sources"": 0, ""approx_minutes"": 0 } }";
}
