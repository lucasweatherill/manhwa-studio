import { useEffect, useRef, useState } from 'react'
import { eta, etaText } from './eta'

export type Job = {
  projectId: string
  title: string
  key: string
  label: string
  tab: string
  running: boolean
  state: string
  progress: string
  error: string | null
  panels: number
  audioOnly: boolean
}

type Alerts = { notify: boolean; sound: boolean }
const ALERTS_KEY = 'manhwa.alerts'

export function loadAlerts(): Alerts {
  try {
    return { notify: false, sound: true, ...JSON.parse(localStorage.getItem(ALERTS_KEY) ?? '{}') }
  } catch {
    return { notify: false, sound: true }
  }
}

function saveAlerts(a: Alerts) {
  localStorage.setItem(ALERTS_KEY, JSON.stringify(a))
}

/** A short chime: rising for done, falling for failed or paused. */
export function chime(good: boolean) {
  try {
    const ctx = new AudioContext()
    const notes = good ? [660, 880] : [440, 330]
    notes.forEach((f, i) => {
      const o = ctx.createOscillator()
      const g = ctx.createGain()
      o.frequency.value = f
      o.type = 'sine'
      const t = ctx.currentTime + i * 0.18
      g.gain.setValueAtTime(0.0001, t)
      g.gain.exponentialRampToValueAtTime(0.25, t + 0.02)
      g.gain.exponentialRampToValueAtTime(0.0001, t + 0.35)
      o.connect(g).connect(ctx.destination)
      o.start(t)
      o.stop(t + 0.4)
    })
    setTimeout(() => ctx.close(), 1200)
  } catch {
    // no audio
  }
}

const id = (j: Job) => `${j.projectId}:${j.key}`
const href = (j: Job) => `#/p/${j.projectId}/${j.tab}`

/** Polls every job across all stories and raises alerts when one finishes, fails or pauses. */
export function useActivity() {
  const [jobs, setJobs] = useState<Job[]>([])
  const [finished, setFinished] = useState<Job[]>([])
  const [alerts, setAlertsState] = useState<Alerts>(loadAlerts)
  const prev = useRef<Map<string, Job> | null>(null)
  const alertsRef = useRef(alerts)
  alertsRef.current = alerts

  useEffect(() => {
    let stop = false
    const baseTitle = document.title
    const onVisible = () => {
      if (!document.hidden) document.title = baseTitle
    }
    document.addEventListener('visibilitychange', onVisible)

    async function tick() {
      try {
        const res = await fetch('/api/activity')
        if (!res.ok) return
        const list: Job[] = await res.json()
        const before = prev.current
        if (before) {
          for (const j of list) {
            const was = before.get(id(j))
            const paused = j.key === 'queue' && j.state === 'waiting' && was?.state !== 'waiting'
            if ((was?.running && !j.running) || paused) alert(j, paused)
          }
        }
        prev.current = new Map(list.map((j) => [id(j), j]))
        setJobs(list)
      } catch {
        // the app may be restarting
      }
    }

    function alert(j: Job, paused: boolean) {
      const ok = !paused && j.state !== 'failed' && j.state !== 'stopped'
      const head = paused ? 'Paused' : ok ? 'Done' : j.state === 'stopped' ? 'Stopped' : 'Failed'
      const body = paused || !ok ? j.error || j.progress : `${j.label} is ready.`
      setFinished((f) => [{ ...j, state: paused ? 'waiting' : j.state }, ...f.filter((x) => id(x) !== id(j))].slice(0, 5))
      const a = alertsRef.current
      if (a.sound) chime(ok)
      if (document.hidden) document.title = `${ok ? '✓' : '!'} ${head}: ${j.label} · Manhwa Studio`
      if (a.notify && 'Notification' in window && Notification.permission === 'granted') {
        const n = new Notification(`${head}: ${j.title}, ${j.label}`, { body, tag: id(j) })
        n.onclick = () => {
          window.focus()
          location.hash = href(j)
          n.close()
        }
      }
    }

    tick()
    const loop = async () => {
      while (!stop) {
        await new Promise((r) => setTimeout(r, 4000))
        if (!stop) await tick()
      }
    }
    loop()
    return () => {
      stop = true
      document.removeEventListener('visibilitychange', onVisible)
    }
  }, [])

  async function setAlerts(a: Alerts) {
    if (a.notify && 'Notification' in window && Notification.permission !== 'granted') {
      const p = await Notification.requestPermission()
      if (p !== 'granted') a = { ...a, notify: false }
    }
    saveAlerts(a)
    setAlertsState(a)
  }

  return {
    running: jobs.filter((j) => j.running),
    finished,
    dismiss: (j: Job) => setFinished((f) => f.filter((x) => id(x) !== id(j))),
    alerts,
    setAlerts,
  }
}

export function AlertsMenu({ alerts, setAlerts }: { alerts: Alerts; setAlerts: (a: Alerts) => void }) {
  const [open, setOpen] = useState(false)
  const supported = 'Notification' in window
  const blocked = supported && Notification.permission === 'denied'
  return (
    <div className="relative">
      <button
        className="text-sm font-medium text-slate-600 hover:text-slate-900"
        onClick={() => setOpen(!open)}
        title="Alerts when something finishes"
      >
        {alerts.notify || alerts.sound ? '🔔' : '🔕'} Alerts
      </button>
      {open && (
        <div className="absolute right-0 z-20 mt-2 w-72 rounded-xl border border-slate-200 bg-white p-4 text-sm shadow-lg">
          <p className="mb-3 text-slate-600">When a part, video, check or queue finishes, fails or pauses:</p>
          <label className="mb-2 flex items-center gap-2">
            <input
              type="checkbox"
              checked={alerts.notify}
              disabled={!supported || blocked}
              onChange={(e) => setAlerts({ ...alerts, notify: e.target.checked })}
            />
            Show a desktop notification
          </label>
          {blocked && <p className="mb-2 text-xs text-amber-700">Notifications are blocked for this site in your browser settings.</p>}
          <label className="mb-3 flex items-center gap-2">
            <input type="checkbox" checked={alerts.sound} onChange={(e) => setAlerts({ ...alerts, sound: e.target.checked })} />
            Play a sound
          </label>
          <div className="flex items-center justify-between">
            <button className="text-indigo-700 hover:underline" onClick={() => chime(true)}>
              Test sound
            </button>
            <button className="text-slate-500 hover:underline" onClick={() => setOpen(false)}>
              Close
            </button>
          </div>
          <p className="mt-3 text-xs text-slate-500">Alerts work while the app is open in a tab, even in the background.</p>
        </div>
      )}
    </div>
  )
}

export function ActivityStrip({ running, finished, dismiss }: Pick<ReturnType<typeof useActivity>, 'running' | 'finished' | 'dismiss'>) {
  if (running.length === 0 && finished.length === 0) return null
  return (
    <div className="mb-6 space-y-2">
      {running.map((j) => {
        const left = etaText(eta(id(j), j.state, j.progress, j.panels, j.audioOnly))
        return (
          <a
            key={id(j)}
            href={href(j)}
            className="flex flex-wrap items-center gap-x-3 gap-y-1 rounded-lg border border-indigo-200 bg-indigo-50 px-3 py-2 text-sm hover:bg-indigo-100"
          >
            <span className="h-2 w-2 animate-pulse rounded-full bg-indigo-500" />
            <span className="font-medium">{j.title}</span>
            <span>{j.label}</span>
            <span className="text-slate-600">{j.progress}</span>
            {left && <span className="ml-auto text-indigo-800">{left}</span>}
          </a>
        )
      })}
      {finished.map((j) => {
        const ok = j.state !== 'failed' && j.state !== 'waiting' && j.state !== 'stopped'
        return (
          <div
            key={id(j)}
            className={`flex flex-wrap items-center gap-x-3 gap-y-1 rounded-lg border px-3 py-2 text-sm ${
              ok ? 'border-green-200 bg-green-50' : 'border-amber-200 bg-amber-50'
            }`}
          >
            <span>{ok ? '✓' : '!'}</span>
            <a href={href(j)} className="font-medium hover:underline" onClick={() => dismiss(j)}>
              {j.title}: {j.label}
            </a>
            <span className="text-slate-600">{ok ? 'is ready' : j.error || j.progress}</span>
            <button className="ml-auto text-slate-500 hover:text-slate-800" onClick={() => dismiss(j)} title="Dismiss">
              ✕
            </button>
          </div>
        )
      })}
    </div>
  )
}
