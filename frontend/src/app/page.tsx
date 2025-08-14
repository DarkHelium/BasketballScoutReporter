import Link from "next/link";
import PlayerSearchForm from "@/components/PlayerSearchForm";

export default function Home() {
  return (
    <div className="min-h-screen bg-gray-50">
      <header className="bg-white shadow-sm border-b">
        <div className="max-w-7xl mx-auto px-4 sm:px-6 lg:px-8">
          <div className="flex justify-between items-center py-6">
            <div className="flex items-center">
              <h1 className="text-2xl font-bold text-gray-900">
                🏀 Basketball Scout Reporter
              </h1>
            </div>
            <nav className="flex space-x-8">
              <Link href="/" className="text-gray-500 hover:text-gray-900">
                Home
              </Link>
              <Link href="/players" className="text-gray-500 hover:text-gray-900">
                Players
              </Link>
            </nav>
          </div>
        </div>
      </header>

      <main className="max-w-7xl mx-auto py-12 px-4 sm:px-6 lg:px-8">
        <div className="text-center">
          <h2 className="text-4xl font-extrabold text-gray-900 sm:text-5xl">
            AI-Powered Basketball Scouting
          </h2>
          <p className="mt-4 text-xl text-gray-600 max-w-3xl mx-auto">
            Analyze film study transcripts and generate comprehensive scouting reports with 
            evidence-backed claims, confidence scoring, and professional insights.
          </p>
        </div>

        <div className="mt-16 grid grid-cols-1 md:grid-cols-3 gap-8">
          <div className="bg-white rounded-lg shadow p-6">
            <div className="text-center">
              <div className="text-3xl mb-4">🎥</div>
              <h3 className="text-lg font-medium text-gray-900 mb-2">Film Analysis</h3>
              <p className="text-gray-600">
                Upload YouTube film study videos and automatically extract detailed scouting insights.
              </p>
            </div>
          </div>

          <div className="bg-white rounded-lg shadow p-6">
            <div className="text-center">
              <div className="text-3xl mb-4">📊</div>
              <h3 className="text-lg font-medium text-gray-900 mb-2">Structured Reports</h3>
              <p className="text-gray-600">
                Get organized reports with strengths, flaws, tendencies, and defensive analysis.
              </p>
            </div>
          </div>

          <div className="bg-white rounded-lg shadow p-6">
            <div className="text-center">
              <div className="text-3xl mb-4">🎯</div>
              <h3 className="text-lg font-medium text-gray-900 mb-2">Evidence-Based</h3>
              <p className="text-gray-600">
                Every claim is backed by timestamped video evidence with confidence scoring.
              </p>
            </div>
          </div>
        </div>

        <div className="mt-12">
          <PlayerSearchForm />
        </div>

        <div className="mt-16 border-t pt-8">
          <h3 className="text-lg font-medium text-gray-900 mb-4">Quick Start</h3>
          <div className="bg-gray-100 rounded-lg p-4">
            <ol className="list-decimal list-inside space-y-2 text-gray-700">
              <li>Navigate to a player's film study page</li>
              <li>Add YouTube film study videos</li>
              <li>Extract transcripts and analyze with AI</li>
              <li>Review generated scouting reports</li>
              <li>Export professional PDF reports</li>
            </ol>
          </div>
        </div>
      </main>
    </div>
  );
}
