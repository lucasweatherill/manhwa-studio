import { useEffect, useState } from 'react'
import { api, auth, type Me, type Status } from './api'
import VoicesPage from './VoicesPage'
import ProjectsPage from './ProjectsPage'
import ProjectPage from './ProjectPage'
import SpendingPage from './SpendingPage'
import AccountPage from './AccountPage'
import SignIn from './SignIn'
import { Tour, tours } from './Tour'
import { GUIDE_URL } from './guide'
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

/** Signs in first (or creates the first account), then shows the app. */
export default function App() {
  const [state, setState] = useState<{ needsSetup: boolean; me: Me | null } | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const check = () =>
      auth
        .me()
        .then((r) => setState({ needsSetup: r.needsSetup, me: r.user }))
        .catch((e: Error) => setError(e.message))
    check()
    window.addEventListener('manhwa:signed-out', check)
    return () => window.removeEventListener('manhwa:signed-out', check)
  }, [])

  if (error) return <p className="m-8 rounded-lg bg-red-50 p-4 text-red-800">Could not reach the app: {error}</p>
  if (!state) return null
  if (!state.me) return <SignIn setup={state.needsSetup} onDone={(me) => setState({ needsSetup: false, me })} />
  return <Shell me={state.me} setMe={(me) => setState({ needsSetup: false, me })} signOut={() => setState({ needsSetup: false, me: null })} />
}

function Shell({ me, setMe, signOut }: { me: Me; setMe: (m: Me) => void; signOut: () => void }) {
  const [status, setStatus] = useState<Status | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [help, setHelp] = useState(false)
  const [tour, setTour] = useState<string | null>(null)
  const route = useHash().split('?')[0].split('/')
  const activity = useActivity()
  const page = route[0] === 'p' && route[1] ? 'project' : route[0] === '' ? 'home' : null

  useEffect(() => {
    api.status().then(setStatus).catch((e: Error) => setError(e.message))
  }, [])

  // Each tour shows once, the first time its page is opened.
  useEffect(() => {
    if (!page || !status?.hasKey || me.toursSeen.includes(page)) return
    const t = setTimeout(() => setTour(page), 900)
    return () => clearTimeout(t)
  }, [page, status, me.toursSeen])

  async function closeTour() {
    const t = tour
    setTour(null)
    if (t && !me.toursSeen.includes(t)) setMe(await auth.tourSeen(t))
  }

  const nav = (href: string, label: string, active: boolean, tourId?: string) => (
    <a href={href} data-tour={tourId} className={`text-sm font-medium ${active ? 'text-indigo-700' : 'text-slate-600 hover:text-slate-900'}`}>
      {label}
    </a>
  )

  return (
    <div className="mx-auto max-w-6xl px-6 py-8">
      <header className="mb-8 flex flex-wrap items-baseline justify-between gap-3">
        <a href="#/" className="text-2xl font-bold tracking-tight">
          Manhwa Studio
        </a>
        <nav className="flex flex-wrap items-baseline gap-6">
          {nav('#/', 'Stories', route[0] === '' || route[0] === 'p')}
          {nav('#/voices', 'Voices', route[0] === 'voices', 'nav-voices')}
          {nav('#/spending', 'Spending', route[0] === 'spending', 'nav-spending')}
          <span data-tour="nav-alerts">
            <AlertsMenu alerts={activity.alerts} setAlerts={activity.setAlerts} />
          </span>
          <div className="relative" data-tour="nav-help">
            <button className="text-sm font-medium text-slate-600 hover:text-slate-900" onClick={() => setHelp(!help)}>
              Help
            </button>
            {help && (
              <div className="absolute right-0 z-20 mt-2 w-56 rounded-xl border border-slate-200 bg-white p-2 text-sm shadow-lg">
                <a className="block rounded px-3 py-2 hover:bg-slate-50" href={GUIDE_URL} target="_blank" rel="noreferrer" onClick={() => setHelp(false)}>
                  User guide ↗
                </a>
                {page && (
                  <button
                    className="block w-full rounded px-3 py-2 text-left hover:bg-slate-50"
                    onClick={() => {
                      setHelp(false)
                      setTour(page)
                    }}
                  >
                    Tour of this page
                  </button>
                )}
              </div>
            )}
          </div>
          {nav('#/account', me.username, route[0] === 'account')}
          <button
            className="text-sm text-slate-500 hover:text-slate-900"
            onClick={async () => {
              await auth.logout()
              signOut()
            }}
          >
            Sign out
          </button>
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

      {route[0] === 'account' ? (
        <AccountPage me={me} setMe={setMe} />
      ) : (
        status?.hasKey &&
        (route[0] === 'voices' ? (
          <VoicesPage />
        ) : route[0] === 'spending' ? (
          <SpendingPage />
        ) : route[0] === 'p' && route[1] ? (
          <ProjectPage key={route[1]} id={route[1]} step={route[2] ?? 'story'} />
        ) : (
          <ProjectsPage />
        ))
      )}

      {tour && tours[tour] && <Tour key={tour} steps={tours[tour]} onClose={closeTour} />}
    </div>
  )
}
