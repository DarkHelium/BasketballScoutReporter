// API client for Basketball Scout Reporter backend

const API_BASE = process.env.NEXT_PUBLIC_API_URL || 'http://localhost:5293';

export interface FilmSource {
  sourceId: number;
  url: string;
  title: string;
  channel?: string;
  publishedAt?: string;
  hasCaptions: boolean;
  status: string;
}

export interface FilmClaim {
  claimId: number;
  type: string;
  label: string;
  rationale?: string;
  confidence: number;
}

export interface Evidence {
  claimId: number;
  sourceId: number;
  tStartMs: number;
  tEndMs: number;
  quote: string;
  urlWithTs: string;
}

export class ApiClient {
  private baseUrl: string;

  constructor(baseUrl: string = API_BASE) {
    this.baseUrl = baseUrl;
  }

  async discoverFilmSources(playerId: number, query?: string, max?: number): Promise<FilmSource[]> {
    const response = await fetch(`${this.baseUrl}/api/film/sources/discover`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({
        playerId,
        query: query || '',
        max: max || 5,
      }),
    });

    if (!response.ok) {
      throw new Error(`Failed to discover film sources: ${response.statusText}`);
    }

    return response.json();
  }

  async fetchTranscript(sourceId: number): Promise<void> {
    const response = await fetch(`${this.baseUrl}/api/film/sources/${sourceId}/fetch-transcript`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
      },
    });

    if (!response.ok) {
      throw new Error(`Failed to fetch transcript: ${response.statusText}`);
    }
  }

  async extractClaims(playerId: number): Promise<void> {
    const response = await fetch(`${this.baseUrl}/api/film/claims/extract`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({
        playerId,
      }),
    });

    if (!response.ok) {
      throw new Error(`Failed to extract claims: ${response.statusText}`);
    }
  }

  async getClaims(playerId: number): Promise<{
    strengths: FilmClaim[];
    flaws: FilmClaim[];
    tendencies: FilmClaim[];
    defense: FilmClaim[];
  }> {
    const response = await fetch(`${this.baseUrl}/api/film/claims?playerId=${playerId}`);

    if (!response.ok) {
      throw new Error(`Failed to get claims: ${response.statusText}`);
    }

    return response.json();
  }

  async getEvidence(claimId: number): Promise<Evidence[]> {
    const response = await fetch(`${this.baseUrl}/api/film/claims/${claimId}/evidence`);

    if (!response.ok) {
      throw new Error(`Failed to get evidence: ${response.statusText}`);
    }

    return response.json();
  }
}

// Export a default instance
export const apiClient = new ApiClient();
