'use client';

import { useState, useEffect } from 'react';
import { apiClient, FilmSource, FilmClaim } from '@/lib/api';

interface Props {
  playerName: string;
}

type WorkflowStep = 'discover' | 'transcripts' | 'analysis' | 'complete';

interface ScoutingData {
  strengths: FilmClaim[];
  flaws: FilmClaim[];
  tendencies: FilmClaim[];
  defense: FilmClaim[];
}

export default function FilmStudyWorkflow({ playerName }: Props) {
  const [currentStep, setCurrentStep] = useState<WorkflowStep>('discover');
  const [filmSources, setFilmSources] = useState<FilmSource[]>([]);
  const [scoutingData, setScoutingData] = useState<ScoutingData | null>(null);
  const [isLoading, setIsLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const stepTitles = {
    discover: 'Step 1: Discover Film Sources',
    transcripts: 'Step 2: Extract Transcripts', 
    analysis: 'Step 3: Generate Analysis',
    complete: 'Step 4: Review Results'
  };

  const discoverVideos = async () => {
    setIsLoading(true);
    setError(null);
    try {
      const sources = await apiClient.discoverFilmSources(
        1, // We'll use player name instead of ID in backend
        `${playerName} basketball film study breakdown scouting`,
        5
      );
      setFilmSources(sources);
      setCurrentStep('transcripts');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to discover videos');
    } finally {
      setIsLoading(false);
    }
  };

  const extractTranscripts = async () => {
    setIsLoading(true);
    setError(null);
    try {
      // Process each source sequentially
      for (const source of filmSources) {
        await apiClient.fetchTranscript(source.sourceId);
      }
      setCurrentStep('analysis');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to extract transcripts');
    } finally {
      setIsLoading(false);
    }
  };

  const generateAnalysis = async () => {
    setIsLoading(true);
    setError(null);
    try {
      await apiClient.extractClaims(1); // Player ID placeholder
      const claims = await apiClient.getClaims(1);
      setScoutingData(claims);
      setCurrentStep('complete');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to generate analysis');
    } finally {
      setIsLoading(false);
    }
  };

  const renderStepContent = () => {
    switch (currentStep) {
      case 'discover':
        return (
          <div className="text-center py-12">
            <div className="text-6xl mb-4">🔍</div>
            <h3 className="text-xl text-blue-800 font-semibold mb-4">Ready to find film studies for {playerName}</h3>
            <p className="text-gray-600 mb-8 max-w-2xl mx-auto">
              We'll search YouTube for basketball breakdown videos, film studies, and scouting content about {playerName}
            </p>
            <button
              onClick={discoverVideos}
              disabled={isLoading}
              className="px-8 py-3 bg-green-600 text-white rounded-lg hover:bg-green-700 focus:outline-none focus:ring-2 focus:ring-green-500 disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer transition-colors duration-200"
            >
              {isLoading ? 'Searching YouTube...' : 'Discover Videos'}
            </button>
          </div>
        );

      case 'transcripts':
        return (
          <div>
            <div className="bg-white rounded-lg shadow mb-6">
              <div className="px-6 py-4 border-b">
                <h3 className="text-lg font-semibold">Found {filmSources.length} Film Sources</h3>
              </div>
              <div className="p-6">
                <div className="space-y-4">
                  {filmSources.map((source) => (
                    <div key={source.sourceId} className="border rounded-lg p-4">
                      <div className="flex items-start justify-between">
                        <div className="flex-1">
                          <h4 className="font-medium text-gray-900">{source.title}</h4>
                          <p className="text-sm text-gray-500">{source.channel}</p>
                          <p className="text-xs text-gray-400 mt-1">{source.url}</p>
                        </div>
                        <span className={`px-2 py-1 text-xs rounded ${
                          source.hasCaptions ? 'bg-green-100 text-green-800' : 'bg-yellow-100 text-yellow-800'
                        }`}>
                          {source.hasCaptions ? 'Has Captions' : 'Auto Captions'}
                        </span>
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            </div>
            
            <div className="text-center">
              <button
                onClick={extractTranscripts}
                disabled={isLoading}
                className="px-8 py-3 bg-blue-600 text-white rounded-lg hover:bg-blue-700 focus:outline-none focus:ring-2 focus:ring-blue-500 disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer transition-colors duration-200"
              >
                {isLoading ? 'Extracting Transcripts...' : 'Extract Transcripts'}
              </button>
            </div>
          </div>
        );

      case 'analysis':
        return (
          <div className="text-center py-12">
            <div className="text-6xl mb-4">🧠</div>
            <h3 className="text-xl font-semibold mb-4">Transcripts Ready for Analysis</h3>
            <p className="text-gray-600 mb-8 max-w-2xl mx-auto">
              AI will now analyze the transcripts to extract strengths, flaws, tendencies, and defensive insights with evidence-backed claims
            </p>
            <button
              onClick={generateAnalysis}
              disabled={isLoading}
              className="px-8 py-3 bg-purple-600 text-white rounded-lg hover:bg-purple-700 focus:outline-none focus:ring-2 focus:ring-purple-500 disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer transition-colors duration-200"
            >
              {isLoading ? 'Analyzing with AI...' : 'Generate Scouting Report'}
            </button>
          </div>
        );

      case 'complete':
        return (
          <div>
            {scoutingData && (
              <div className="grid grid-cols-1 lg:grid-cols-4 gap-6">
                <ClaimsSection title="Strengths" claims={scoutingData.strengths} color="green" />
                <ClaimsSection title="Flaws" claims={scoutingData.flaws} color="red" />
                <ClaimsSection title="Tendencies" claims={scoutingData.tendencies} color="blue" />
                <ClaimsSection title="Defense" claims={scoutingData.defense} color="purple" />
              </div>
            )}
            
            <div className="mt-8 flex justify-center gap-4">
              <button className="px-6 py-2 border border-gray-300 rounded-md text-gray-700 hover:bg-gray-50 cursor-pointer transition-colors duration-200">
                Regenerate Analysis
              </button>
              <button className="px-6 py-2 bg-blue-600 text-white rounded-md hover:bg-blue-700 cursor-pointer transition-colors duration-200">
                Export PDF Report
              </button>
            </div>
          </div>
        );
    }
  };

  return (
    <div>
      {/* Progress Bar */}
      <div className="mb-8">
        <div className="flex items-center justify-between mb-4">
          {Object.entries(stepTitles).map(([step, title], index) => (
            <div
              key={step}
              className={`flex items-center ${index < Object.keys(stepTitles).length - 1 ? 'flex-1' : ''}`}
            >
              <div
                className={`w-8 h-8 rounded-full flex items-center justify-center text-sm font-medium ${
                  step === currentStep
                    ? 'bg-blue-600 text-white'
                    : Object.keys(stepTitles).indexOf(step) < Object.keys(stepTitles).indexOf(currentStep)
                    ? 'bg-green-600 text-white'
                    : 'bg-gray-200 text-gray-500'
                }`}
              >
                {index + 1}
              </div>
              {index < Object.keys(stepTitles).length - 1 && (
                <div
                  className={`flex-1 h-1 mx-4 ${
                    Object.keys(stepTitles).indexOf(currentStep) > index ? 'bg-green-600' : 'bg-gray-200'
                  }`}
                />
              )}
            </div>
          ))}
        </div>
        <h2 className="text-xl font-semibold text-gray-900">{stepTitles[currentStep]}</h2>
      </div>

      {/* Error Display */}
      {error && (
        <div className="mb-6 bg-red-50 border border-red-200 rounded-lg p-4">
          <div className="flex">
            <div className="text-red-400">⚠️</div>
            <div className="ml-3">
              <h3 className="text-sm font-medium text-red-800">Error</h3>
              <div className="mt-2 text-sm text-red-700">{error}</div>
            </div>
          </div>
        </div>
      )}

      {/* Step Content */}
      <div className="bg-white rounded-lg shadow p-6">
        {renderStepContent()}
      </div>
    </div>
  );
}

function ClaimsSection({ title, claims, color }: { title: string; claims: FilmClaim[]; color: string }) {
  const colorClasses = {
    green: 'bg-green-50 border-green-200 text-green-800',
    red: 'bg-red-50 border-red-200 text-red-800', 
    blue: 'bg-blue-50 border-blue-200 text-blue-800',
    purple: 'bg-purple-50 border-purple-200 text-purple-800'
  };

  return (
    <section className="bg-white rounded-lg shadow">
      <div className={`px-4 py-3 border-b rounded-t-lg ${colorClasses[color as keyof typeof colorClasses]}`}>
        <h2 className="font-semibold">{title}</h2>
      </div>
      <div className="p-4 space-y-3">
        {claims.length === 0 ? (
          <p className="text-gray-500 text-sm">No claims found</p>
        ) : (
          claims.map((claim) => (
            <div key={claim.claimId} className={`border rounded p-3 ${colorClasses[color as keyof typeof colorClasses]}`}>
              <div className="flex justify-between items-start mb-2">
                <span className="font-medium text-sm">{claim.label}</span>
                <span className="text-xs">{'★'.repeat(claim.confidence)}{'☆'.repeat(5 - claim.confidence)}</span>
              </div>
              {claim.rationale && (
                <p className="text-xs mb-2">{claim.rationale}</p>
              )}
              <button className="text-xs text-blue-600 hover:text-blue-800 cursor-pointer transition-colors duration-200">
                View Evidence
              </button>
            </div>
          ))
        )}
      </div>
    </section>
  );
}
