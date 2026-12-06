import { useEffect, useState } from 'react'
import { api, type Status } from './api'
import VoicesPage from './VoicesPage'

export default function App() {
  const [status, setStatus] = useState<Status | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    api.status().then(setStatus).catch((e: Error) => setError(e.message))
  }, [])

  return (
    <div className="mx-auto max-w-5xl px-6 py-8">
      <header className="mb-8 flex items-baseline justify-between">
        <h1 className="text-2xl font-bold tracking-tight">Manhwa Studio</h1>
        <nav className="text-sm font-medium text-indigo-700">Voices</nav>
      </header>

      {error && <p className="rounded-lg bg-red-50 p-4 text-red-800">Could not reach the API: {error}</p>}

      {status && !status.hasKey && (
        <section className="rounded-xl border border-amber-300 bg-amber-50 p-6">
          <h2 className="mb-2 text-lg font-semibold">Add your OpenRouter key</h2>
          <p className="mb-3 text-sm">Run this once in the repo folder, then restart the app:</p>
          <pre className="overflow-x-auto rounded bg-slate-900 p-3 text-sm text-slate-100">
            dotnet user-secrets set OpenRouter:ApiKey sk-or-... --project src/Manhwa.Api
          </pre>
        </section>
      )}

      {status?.hasKey && <VoicesPage />}
    </div>
  )
}
