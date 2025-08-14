awesome — let’s turn “find film studies with transcripts and feed to AI” into a clean, end-to-end feature that bolts onto your C#/SQL + Next.js tracker.

# Project architecture (monorepo)

```
/basketball-stats-tracker
  /api            # ASP.NET Core Web API (C#)
  /domain         # C# domain models + DTOs
  /infra          # EF Core, SQL migrations, repositories
  /jobs           # Background jobs (Hangfire) for long tasks
  /ml             # Optional microservices (Python):
                  #  - transcript-grabber
                  #  - claim-extractor (calls your LLM endpoint)
  /web            # Next.js app (Film Study UI + dashboards)
  /scripts        # Dev scripts (seed, import samples)
  /tests          # xUnit (API) + Playwright (web)
```

---

# Data model (new tables for Film Study)

```sql
-- Source videos (YouTube or MP4 URLs)
CREATE TABLE film_sources (
  source_id INT IDENTITY PRIMARY KEY,
  url NVARCHAR(500) NOT NULL UNIQUE,
  platform NVARCHAR(50) NOT NULL,       -- 'youtube'
  external_id NVARCHAR(100) NOT NULL,   -- YouTube videoId
  title NVARCHAR(300) NOT NULL,
  channel NVARCHAR(200) NULL,
  published_at DATETIME2 NULL,
  duration_seconds INT NULL,
  has_captions BIT NOT NULL DEFAULT 0,
  created_at DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
  status NVARCHAR(20) NOT NULL DEFAULT 'new'  -- new|queued|processed|error
);

-- Raw transcript segments from the platform
CREATE TABLE film_transcript_segments (
  segment_id BIGINT IDENTITY PRIMARY KEY,
  source_id INT NOT NULL REFERENCES film_sources(source_id),
  t_start_ms INT NOT NULL,
  t_end_ms INT NOT NULL,
  lang NVARCHAR(10) NOT NULL DEFAULT 'en',
  text NVARCHAR(MAX) NOT NULL,
  is_auto_caption BIT NOT NULL DEFAULT 0,
  idx_in_source INT NOT NULL
);
CREATE INDEX IX_segments_source_idx ON film_transcript_segments(source_id, idx_in_source);

-- Link a film source to the player it's about (many-to-many is allowed)
CREATE TABLE film_source_players (
  source_id INT NOT NULL REFERENCES film_sources(source_id),
  player_id INT NOT NULL REFERENCES players(player_id),
  PRIMARY KEY (source_id, player_id)
);

-- Claims extracted from transcripts (normalized)
CREATE TABLE film_claims (
  claim_id BIGINT IDENTITY PRIMARY KEY,
  player_id INT NOT NULL REFERENCES players(player_id),
  claim_type NVARCHAR(30) NOT NULL, -- 'strength'|'flaw'|'tendency'|'defense'
  label NVARCHAR(300) NOT NULL,     -- short canonical statement
  rationale NVARCHAR(MAX) NULL,     -- 1-2 sentence explanation
  confidence TINYINT NOT NULL,      -- 1..5 (sources/backing)
  created_at DATETIME2 NOT NULL DEFAULT SYSDATETIME()
);

-- Evidence for each claim (which video segments support it)
CREATE TABLE film_claim_evidence (
  claim_id BIGINT NOT NULL REFERENCES film_claims(claim_id) ON DELETE CASCADE,
  source_id INT NOT NULL REFERENCES film_sources(source_id),
  t_start_ms INT NOT NULL,
  t_end_ms INT NOT NULL,
  quote NVARCHAR(MAX) NULL,
  PRIMARY KEY (claim_id, source_id, t_start_ms)
);

-- Optional: embeddings for transcript RAG or dedup
CREATE TABLE film_embeddings (
  segment_id BIGINT NOT NULL REFERENCES film_transcript_segments(segment_id) ON DELETE CASCADE,
  model NVARCHAR(100) NOT NULL,
  dim INT NOT NULL,
  -- store as VARBINARY (float32[]) or JSON; or use external vector DB (Qdrant/Milvus)
  vector VARBINARY(MAX) NOT NULL,
  PRIMARY KEY (segment_id, model)
);
```

> Keep using SQL Server. If you want vector search later, either (a) store float32 arrays in `VARBINARY` and compute cosine in app, or (b) attach a sidecar vector DB (Qdrant) with the segment\_id as foreign key.

---

# Core flows

## 1) “Add film source” (by player name or URL)

**Input:** player name (e.g., “Jalen Brunson”) or a YouTube URL
**Output:** `film_sources` row + transcript segments

Steps:

1. **Discovery (YouTube search)** *(server or script)*: find top 3–6 “breakdown / film study / scouting” videos.
2. **Create** `film_sources` rows (status=`queued`) and `film_source_players` mapping.
3. **Jobs** enqueue `TranscriptGrab(source_id)`.

## 2) “TranscriptGrab(source\_id)” (background job)

* Use **youtube-transcript-api** (Python) or **YoutubeExplode** (.NET) to fetch captions.
* Normalize to segments (`t_start_ms`, `t_end_ms`, `text`), strip boilerplate, persist into `film_transcript_segments`.
* Update `film_sources.status = 'processed'` or `'error'`.

## 3) “ExtractClaims(player\_id)” (background job)

* Collect segments from all processed sources for that `player_id`.
* **Chunking:** group segments into 45–90 s windows (or YouTube chapters if present).
* **Prompt LLM** (gpt-oss) with the chunks and a strict **JSON schema** to extract:

  * strengths\[], flaws\[], tendencies\[], defense\[]
  * each item requires ≥1 evidence `{source_id, t_start_ms, quote}`
* **Merge & de-dup:** cosine similarity on labels; bump confidence by number of unique sources.
* Persist into `film_claims` + `film_claim_evidence`.

## 4) UI consumption

* Player page → **Film Study** tab shows:

  * Three columns: **Strengths / Flaws / Tendencies** (badges with confidence ★1–5)
  * Each bullet expands → **timestamped evidence** with “Open on YouTube” link
  * “Regenerate” button (reruns ExtractClaims), “Approve/Edit” for manual tweaks

---

# API surface (first pass)

```
# Film sources
POST   /api/film/sources/discover   { playerId, max: 5 } -> [FilmSource]
POST   /api/film/sources            { url, playerId }    -> FilmSource
GET    /api/film/sources?playerId=  -> [FilmSource]
POST   /api/film/sources/{id}/fetch-transcript          # enqueue TranscriptGrab

# Claims
POST   /api/film/claims/extract     { playerId }         # enqueue ExtractClaims
GET    /api/film/claims?playerId=   -> { strengths, flaws, tendencies, defense }

# Evidence
GET    /api/film/claims/{claimId}/evidence              -> [Evidence]
PUT    /api/film/claims/{claimId}   { label, rationale } # allow analyst edits
```

**DTO shapes**

```csharp
public record FilmSourceDto(int SourceId, string Url, string Title, string Channel, DateTime? PublishedAt, bool HasCaptions, string Status);
public record FilmClaimDto(long ClaimId, string Type, string Label, string Rationale, int Confidence);
public record EvidenceDto(long ClaimId, int SourceId, int TStartMs, int TEndMs, string Quote, string UrlWithTs);
```

---

# Backend implementation (C#)

### EF Core & Migrations

* Add entities for the new tables.
* Create migrations in `/infra` and apply.

### Services (in `/app`)

```csharp
public interface IFilmDiscoveryService {
  Task<IReadOnlyList<FilmSourceDto>> DiscoverAsync(int playerId, string query, int max);
}
public interface ITranscriptService {
  Task EnqueueFetchAsync(int sourceId);
}
public interface IClaimExtractionService {
  Task EnqueueExtractAsync(int playerId);
}
```

### Background jobs (in `/jobs`, Hangfire)

* `TranscriptGrabJob.Run(int sourceId)`

  * Calls Python microservice or .NET caption fetcher (YoutubeExplode).
* `ExtractClaimsJob.Run(int playerId)`

  * Loads segments → sends to LLM endpoint → persists claims + evidence.

> Hangfire gives you retries, dashboards, and scheduling out of the box.

### LLM client (OpenAI-compatible via vLLM or remote)

```csharp
public class LlmClient {
  private readonly HttpClient _http;
  public LlmClient(HttpClient http) => _http = http;

  public async Task<string> ExtractClaimsAsync(string playerName, IEnumerable<TranscriptChunk> chunks) {
    var req = new {
      model = "openai/gpt-oss-20b",
      response_format = new { type = "json_object" },
      messages = new[] {
        new { role="system", content=SystemPrompt },
        new { role="user", content=$"PLAYER: {playerName}\n{BuildChunkText(chunks)}\nTASK: Extract claims JSON." }
      }
    };
    var res = await _http.PostAsJsonAsync("/v1/chat/completions", req);
    res.EnsureSuccessStatusCode();
    return await res.Content.ReadAsStringAsync();
  }
}
```

**SystemPrompt (tight)**

```
You are a basketball scouting assistant.
You receive transcript snippets (with timestamps) from film-study videos about a single player.
RULES:
- Output strict JSON with keys: strengths[], flaws[], tendencies[], defense[].
- Each item: { "label": <short>, "rationale": <1 sentence>, "evidence": [{ "source_id": <int>, "t_start_ms": <int>, "quote": <<=200 chars> }] }.
- Use only provided text. Do not invent. Merge near-duplicates.
- Keep 4–8 strengths, 3–6 flaws, 3–6 tendencies, 2–5 defense items.
```

---

# Python sidecars (optional but practical)

## `/ml/transcript-grabber` (FastAPI)

* Endpoint: `POST /grab?source_id=X&video_id=Y`
* Uses `youtube-transcript-api` to fetch captions; returns list of `{start, duration, text}`.
* Your C# job receives and saves to SQL.

## `/ml/claim-extractor` (FastAPI)

* Endpoint: `POST /extract`
* Input: `{ player, chunks: [{source_id, t_start_ms, t_end_ms, text}], model: "openai/gpt-oss-20b" }`
* Calls your **vLLM** server (OpenAI-compatible) and returns the JSON.
* Optional: compute **label similarity** with sentence embeddings and merge.

> If you’d rather stay all-.NET, you can skip Python and use YoutubeExplode + your own HTTP client to the LLM.

---

# Next.js UI (Film Study tab)

**Routes**

```
/players/[playerId]/film
```

**Components**

* `<FilmSourceFinder>`: text box (player name); results list; checkboxes → “Add sources”
* `<FilmSourceTable>`: shows sources, status, “Fetch transcript” action, progress chips
* `<ClaimsBoard>`: four columns (Strengths, Flaws, Tendencies, Defense)

  * Cards show label, ★confidence, “evidence (3)”
  * Evidence modal lists transcript quotes with “Open on YouTube” link (`&t=123s`)
* `<ActionBar>`: “Extract Claims” (disabled while running), “Approve All”, “Export PDF”

**State flow**

* `useSWR` for `/api/film/sources?playerId=`
* Long-running actions call POST endpoints; show toasts and progress (poll job status or Hangfire state)

---

# End-to-end sequence (happy path)

1. Analyst opens **Film Study** tab for Player X → clicks **Discover**
2. Picks 3–5 videos → **Add Sources**
3. Clicks **Fetch Transcripts** → background job populates segments
4. Clicks **Extract Claims** → LLM job produces claims & evidence
5. Claims appear grouped with confidence; analyst expands items, plays linked timestamp, edits a label if needed, **Approves**
6. **Export** adds a “Film Study” section to the player’s scouting PDF and stores JSON in `scouting_reports` (from your existing tracker)

---

# Implementation milestones (1–2 weeks)

**Day 1–2**

* Create tables + EF migrations
* Boilerplate controllers for sources & claims
* Hangfire setup + dashboard

**Day 3**

* Implement YouTube transcript fetcher (choose: .NET *or* Python)
* Save segments; seed with 1–2 videos; verify UI table

**Day 4–5**

* Build claim-extractor service (call your gpt-oss endpoint)
* JSON parsing & persistence; evidence linking
* Basic `<ClaimsBoard>` UI

**Day 6**

* Confidence scoring (unique sources = +1 each, cap at 5)
* Edit/approve flow; audit columns `approved_by`, `approved_at` (optional)

**Day 7**

* UX polish; error handling; retries; quotas
* PDF export (reuse your existing reporting flow)

---

# Resilience & quality

* **Quotas & retries:** back off on YouTube; store transcripts locally to avoid re-hits.
* **Source quality:** prefer channels with manual captions; allow analyst to deselect weak videos.
* **De-bias:** aggregate across multiple sources; show source counts per claim.
* **Legal:** store URLs + short transcript excerpts for evidence; keep full transcripts internal.
* **Observability:** log `source_id`, timings, tokens, #claims; add metrics to Hangfire dashboard.

---

# Optional upgrades (when you’re ready)

* **Chapters-aware chunking:** if chapters exist, use them as semantic sections.
* **Embeddings & RAG:** add “find similar claims” and semantic search over transcripts.
* **Multi-player videos:** split sources across players by NER (“\[Name]” mentions) before extraction.
* **Weight by recency:** use `published_at` to bias summaries to the latest season.
* **Cross-link to stats:** connect claims to your box score/shot profile (e.g., verify “pull-up 3” frequency vs your database).

---

# Quick-start scripts

**Serve gpt-oss with vLLM (OpenAI-compatible)**

```bash
pip install vllm==0.5.*  # or the build that supports gpt-oss
vllm serve openai/gpt-oss-20b --host 0.0.0.0 --port 8009
# set OPENAI_BASE_URL=http://localhost:8009/v1
```

**Chunker (concept)**

```python
def chunk_segments(segments, max_ms=90000):
    chunk, acc = [], 0
    for s in segments:
        dur = s["t_end_ms"] - s["t_start_ms"]
        if acc + dur > max_ms and chunk:
            yield chunk
            chunk, acc = [], 0
        chunk.append(s); acc += dur
    if chunk: yield chunk
```

---

# What to build first (minimum to feel “real”)

1. Add one **player**.
2. Add 3 **YouTube sources**.
3. Fetch transcripts and run **ExtractClaims** once.
4. Render the board with timestamped evidence.

From there, wire **Export to PDF** and iterate.

If you want, I can draft:

* the **C# controllers** (SourcesController, ClaimsController) with full method bodies,
* the **Hangfire jobs** (skeletons) and DI wiring,
* and the **Next.js ClaimsBoard** component (clean, responsive)
  so you can paste and run immediately.
