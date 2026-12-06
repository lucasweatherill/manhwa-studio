import { useEffect, useState } from 'react'
import { api, type Status } from './api'
import VoicesPage from './VoicesPage'
import ProjectsPage from './ProjectsPage'
import ProjectPage from './ProjectPage'
import SpendingPage from './SpendingPage'
import { ActivityStrip, AlertsMenu, useActivity } from './activity'

function useHash() {
  const [hash, setHash] = useState(window.location.hash.replace(/^#\/?/, ''))
  useEffect(() => {
    const onChange = () => setHash(window.location.hash.replace(/^#\/?/, ''))
    window.addEventListener('hashchange', onChange)
    return () => window.removeEventListener('hashchange', onChange)
  }, [])
  return hash
}

export default function App() {
  const [status, setStatus] = useState<Status | null>(null)
  const [error, setError] = useState<string | null>(null)
  const route = useHash().split('?')[0].split('/')
  const activity = useActivity()

  useEffect(() => {
    api.status().then(setStatus).catch((e: Error) => setError(e.message))
  }, [])

  const nav = (href: string, label: string, active: boolean) => (
    <a href={href} className={`text-sm font-medium ${active ? 'text-indigo-700' : 'text-slate-600 hover:text-slate-900'}`}>
      {label}
    </a>
  )

  return (
    <div className="mx-auto max-w-6xl px-6 py-8">
      <header className="mb-8 flex items-baseline justify-between">
        <a href="#/" className="text-2xl font-bold tracking-tight">
          Manhwa Studio
        </a>
        <nav className="flex items-baseline gap-6">
          {nav('#/', 'Stories', route[0] === '' || route[0] === 'p')}
          {nav('#/voices', 'Voices', route[0] === 'voices')}
          {nav('#/spending', 'Spending', route[0] === 'spending')}
          <AlertsMenu alerts={activity.alerts} setAlerts={activity.setAlerts} />
        </nav>
      </header>

      <ActivityStrip running={activity.running} finished={activity.finished} dismiss={activity.dismiss} />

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

      {status?.hasKey &&
        (route[0] === 'voices' ? (
          <VoicesPage />
        ) : route[0] === 'spending' ? (
          <SpendingPage />
        ) : route[0] === 'p' && route[1] ? (
          <ProjectPage key={route[1]} id={route[1]} step={route[2] ?? 'story'} />
        ) : (
          <ProjectsPage />
        ))}
    </div>
  )
}
