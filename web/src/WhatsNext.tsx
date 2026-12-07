import { useEffect, useState } from 'react'
import { api, type Project } from './api'
import { projectProgress, type StageState } from './progress'
import { usd } from './ui'

const STORAGE_KEY = 'whatsNext.collapsed'

const look: Record<StageState, { icon: string; chip: string; icon2: string; name: string }> = {
  done: { icon: '✓', chip: 'border-green-200 bg-green-50/60', icon2: 'bg-green-600 text-white', name: 'Done' },
  active: { icon: '•', chip: 'border-amber-200 bg-amber-50/60', icon2: 'bg-amber-500 text-white', name: 'In progress' },
  todo: { icon: '○', chip: 'border-slate-200 bg-white', icon2: 'bg-slate-200 text-slate-600', name: 'To do' },
  blocked: { icon: '⊘', chip: 'border-slate-200 bg-slate-50 opacity-70', icon2: 'bg-slate-300 text-slate-600', name: 'Blocked' },
}

/** The narrator voice is an app-wide setting; re-read it when the tab changes (it is chosen on the Voice tab). */
export function useChosenVoice(step: string) {
  const [voice, setVoice] = useState<string | null | undefined>(undefined)
  useEffect(() => {
    api.status().then((s) => setVoice(s.settings.voice ?? null)).catch(() => setVoice(undefined))
  }, [step])
  return voice
}

/** Tabs whose stage is done, for the tick in the tab bar. */
export function doneTabs(project: Project, voice: string | null | undefined) {
  return new Set(projectProgress(project, { voice }).stages.filter((s) => s.state === 'done').map((s) => s.tab))
}

/** "What's next" checklist at the top of a story: every stage with its state, plus one highlighted next step. */
export default function WhatsNext({ project, step, voice }: { project: Project; step: string; voice: string | null | undefined }) {
  const [collapsed, setCollapsed] = useState(() => localStorage.getItem(STORAGE_KEY) === '1')
  const toggle = () => {
    localStorage.setItem(STORAGE_KEY, collapsed ? '0' : '1')
    setCollapsed(!collapsed)
  }
  const { stages, next } = projectProgress(project, { voice })
  const doneCount = stages.filter((s) => s.state === 'done').length

  return (
    <section className="mb-4 rounded-xl border border-slate-200 bg-white p-3" data-tour="whats-next">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
        <span className="text-sm font-semibold text-slate-700">What's next</span>
        <a
          href={next.href}
          title={next.why}
          className={`min-w-0 max-w-full truncate rounded-lg px-3 py-1.5 text-sm font-medium ${
            next.waiting ? 'bg-amber-100 text-amber-900 hover:bg-amber-200' : 'bg-indigo-600 text-white hover:bg-indigo-700'
          }`}
        >
          {next.waiting ? '' : '→ '}
          {next.text}
        </a>
        {next.why && !collapsed && <span className="min-w-0 truncate text-xs text-slate-500">{next.why}</span>}
        <span className="ml-auto flex items-center gap-3 text-xs text-slate-500">
          <span>
            {doneCount} of {stages.length} stages done · spent {usd(project.spentUsd ?? 0)}
          </span>
          <button type="button" onClick={toggle} className="text-indigo-700 hover:underline" aria-expanded={!collapsed}>
            {collapsed ? 'Show checklist' : 'Hide'}
          </button>
        </span>
      </div>
      {!collapsed && (
        <ol className="mt-3 grid grid-cols-2 gap-2 sm:grid-cols-4 lg:grid-cols-7">
          {stages.map((s) => {
            const l = look[s.state]
            const here = step === s.tab
            return (
              <li key={s.key}>
                <a
                  href={`#/p/${project.id}/${s.tab}`}
                  title={`${s.label}: ${l.name}${s.optional ? ' (optional)' : ''} · ${s.detail}`}
                  className={`block h-full rounded-lg border px-2.5 py-2 hover:border-indigo-400 ${l.chip} ${here ? 'ring-2 ring-indigo-400' : ''}`}
                >
                  <span className="flex items-center gap-1.5 text-sm font-medium text-slate-800">
                    <span className={`inline-flex h-4 w-4 shrink-0 items-center justify-center rounded-full text-[10px] leading-none ${l.icon2}`}>
                      {l.icon}
                    </span>
                    <span className="truncate">{s.label}</span>
                  </span>
                  <span className="mt-0.5 block text-xs leading-snug text-slate-600">{s.detail}</span>
                </a>
              </li>
            )
          })}
        </ol>
      )}
    </section>
  )
}
