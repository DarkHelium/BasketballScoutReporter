import Link from "next/link";
import FilmStudyWorkflow from "@/components/FilmStudyWorkflow";

export default async function FilmPage({ params }: { params: Promise<{ playerId: string }> }) {
  const { playerId } = await params;
  const playerName = decodeURIComponent(playerId);
  
  return (
    <div className="min-h-screen bg-gray-50">
      <header className="bg-white shadow-sm border-b">
        <div className="max-w-7xl mx-auto px-4 sm:px-6 lg:px-8">
          <div className="flex justify-between items-center py-6">
            <div className="flex items-center">
              <Link href="/" className="text-2xl font-bold text-gray-900 hover:text-gray-700">
                🏀 Basketball Scout Reporter
              </Link>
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

      <main className="max-w-7xl mx-auto py-8 px-4 sm:px-6 lg:px-8">
        <div className="mb-8">
          <h1 className="text-3xl font-bold text-gray-900">
            Film Study - {playerName}
          </h1>
          <p className="mt-2 text-gray-600">
            AI-generated scouting report based on film study transcript analysis
          </p>
        </div>

        <FilmStudyWorkflow playerName={playerName} />
      </main>
    </div>
  );
}


