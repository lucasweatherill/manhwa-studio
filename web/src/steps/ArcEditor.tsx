import { useEffect, useState } from 'react'
import { projects, type ArcPart, type StoryArc } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, Field, SaveBadge, inputClass, useAutosave, usd } from '../ui'

const paceColour: Record<string, string> = {
  fast: 'bg-rose-500',
  medium: 'bg-amber-400',
  slow: 'bg-sky-400',
}

/** What the pace setting asks the writer for. */
const paces = [
  { key: 'fast', label: 'Fast', about: 'Lots happens in few panels: action, big reveals, cliffhangers, short punchy narration.' },
  { key: 'medium', label: 'Medium', about: 'Steady plot movement, with room for reactions and character moments.' },
  { key: 'slow', label: 'Slow', about: 'Fewer events per panel: builds atmosphere, emotion, training or relationships, and lets tension simmer.' },
]
const paceHelp: Record<string, string> = Object.fromEntries(paces.map((p) => [p.key, `${p.label} pace: ${p.about}`]))
const paceBorder: Record<string, string> = { fast: 'border-l-rose-500', medium: 'border-l-amber-400', slow: 'border-l-sky-400' }

/** The story plan from the planning model, shown first on the Episode tab and editable before anything is written. */
export default function ArcEditor({ project, setProject, run }: StepProps) {
  const id = project.id
  const [arc, setArc] = useState<StoryArc | null>(project.arc)
  const [busy, setBusy] = useState(false)
  const [open, setOpen] = useState(true)
  const saveState = useAutosave(arc, (a) => (a ? projects.saveArc(id, a).then(setProject) : Promise.resolve()), arc !== null)

  // A new plan from the server replaces the local copy.
  useEffect(() => {
    if (project.arc?.createdAt !== arc?.createdAt) setArc(project.arc)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [project.arc?.createdAt])

  async function plan() {
    if (arc && !confirm('Replace this plan with a new one? Your edits to it will be lost.')) return
    setBusy(true)
    await run(() => projects.planArc(id))
    setBusy(false)
  }

  const setPart = (i: number, patch: Partial<ArcPart>) =>
    setArc((a) => (a ? { ...a, parts: a.parts.map((p, j) => (j === i ? { ...p, ...patch } : p)) } : a))

  const total = arc?.parts.reduce((n, p) => n + (Number(p.panels) || 0), 0) ?? 0
  const target = project.fullPanelCount
  const secondsPerPanel = (project.wordsPerPanel / 150) * 60
  const mins = (panels: number) => (panels * secondsPerPanel) / 60
  const changes = project.characters.flatMap((c) => c.stages.map((s) => ({ c, s })))

  return (
    <section className="mb-6 rounded-xl border border-slate-200 bg-white p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h3 className="font-semibold">Story arc</h3>
          <p className="text-xs text-slate-500">
            Opus plans the whole story first: pacing, the broad arcs that fill {project.targetMinutes} minutes ({target}{' '}
            panels), and how characters change. Edit anything, then the episode is written part by part from this plan.
          </p>
        </div>
        <div className="flex items-center gap-3">
          {arc && <SaveBadge state={saveState} />}
          {arc && (
            <Button variant="ghost" onClick={() => setOpen(!open)}>
              {open ? 'Collapse' : 'Show plan'}
            </Button>
          )}
          <Button variant={arc ? 'secondary' : 'primary'} busy={busy} disabled={!project.premise.trim()} onClick={plan}>
            {arc ? 'Plan again' : 'Plan the story arc with Opus (~$0.10)'}
          </Button>
        </div>
      </div>

      {arc && (
        <div className="mt-4">
          {/* Pacing bar: one block per part, width = share of the story, colour = pace */}
          <div className="mb-1 flex h-6 overflow-hidden rounded-md text-[10px] font-medium text-white">
            {arc.parts.map((p, i) => (
              <div
                key={i}
                title={`${p.title}: ${p.panels} panels, ${p.pace}`}
                className={`flex items-center justify-center truncate border-r border-white/60 px-1 ${paceColour[p.pace] ?? 'bg-slate-400'}`}
                style={{ width: `${(Number(p.panels) / Math.max(1, total)) * 100}%` }}
              >
                {i + 1}
              </div>
            ))}
          </div>
          <p className={`mb-4 text-xs ${total === target ? 'text-slate-500' : 'text-amber-700'}`}>
            {total} panels, about {mins(total).toFixed(1)} minutes
            {total !== target && ` (your target is ${target} panels / ${project.targetMinutes} min)`} · planned for {usd(arc.costUsd)}
          </p>
          <div className="mb-4 grid gap-2 sm:grid-cols-3">
            {paces.map((p) => (
              <div key={p.key} className="flex gap-3 rounded-lg border border-slate-200 p-3">
                <span className={`mt-0.5 h-5 w-5 shrink-0 rounded ${paceColour[p.key]}`} />
                <div>
                  <p className="text-sm font-semibold">{p.label} pace</p>
                  <p className="text-sm text-slate-600">{p.about}</p>
                </div>
              </div>
            ))}
          </div>
        </div>
      )}

      {arc && open && (
        <div className="space-y-4">
          <Field label="Logline">
            <input className={inputClass} value={arc.logline} onChange={(e) => setArc({ ...arc, logline: e.target.value })} />
          </Field>
          <Field label="Pacing" hint="Where the hook, midpoint twist and climax land, and where the story slows down or speeds up.">
            <textarea className={`${inputClass} h-24`} value={arc.pacing} onChange={(e) => setArc({ ...arc, pacing: e.target.value })} />
          </Field>

          {arc.parts.map((p, i) => {
            const start = arc.parts.slice(0, i).reduce((n, x) => n + Number(x.panels), 0)
            return (
              <article key={i} className={`rounded-lg border border-l-8 border-slate-200 p-3 ${paceBorder[p.pace] ?? ''}`}>
                <div className="mb-2 grid items-end gap-2 sm:grid-cols-[auto_1fr_150px_110px]">
                  <span className="pb-2 text-sm font-semibold text-slate-500">Part {i + 1}</span>
                  <Field label="Part title">
                    <input className={inputClass} value={p.title} onChange={(e) => setPart(i, { title: e.target.value })} />
                  </Field>
                  <Field label="Story pace">
                    <select
                      className={inputClass}
                      value={p.pace}
                      title={paceHelp[p.pace]}
                      onChange={(e) => setPart(i, { pace: e.target.value })}
                    >
                      <option value="fast">Fast</option>
                      <option value="medium">Medium</option>
                      <option value="slow">Slow</option>
                    </select>
                  </Field>
                  <Field label="Panels">
                    <input
                      type="number"
                      min={1}
                      className={inputClass}
                      value={p.panels}
                      onChange={(e) => setPart(i, { panels: Number(e.target.value) || 1 })}
                    />
                  </Field>
                </div>
                <p className="mb-1 text-sm text-slate-700">{paceHelp[p.pace]}</p>
                <p className="mb-2 text-xs text-slate-500">
                  Panels {start + 1} to {start + Number(p.panels)} · about {mins(start).toFixed(1)} to{' '}
                  {mins(start + Number(p.panels)).toFixed(1)} min
                </p>
                <div className="grid gap-3 md:grid-cols-2">
                  <Field label="What happens">
                    <textarea className={`${inputClass} h-28`} value={p.summary} onChange={(e) => setPart(i, { summary: e.target.value })} />
                  </Field>
                  <Field label="Beats (one per line)">
                    <textarea className={`${inputClass} h-28`} value={p.beats} onChange={(e) => setPart(i, { beats: e.target.value })} />
                  </Field>
                </div>
                <div className="mt-2">
                  <Field label="Ends on (hook into the next part)">
                    <input className={inputClass} value={p.endsOn} onChange={(e) => setPart(i, { endsOn: e.target.value })} />
                  </Field>
                </div>
                <div className="mt-2 flex gap-2">
                  <Button
                    variant="ghost"
                    onClick={() =>
                      setArc({
                        ...arc,
                        parts: [
                          ...arc.parts.slice(0, i + 1),
                          { title: 'New part', pace: 'medium', panels: 5, summary: '', beats: '', endsOn: '' },
                          ...arc.parts.slice(i + 1),
                        ],
                      })
                    }
                  >
                    Add a part after
                  </Button>
                  {arc.parts.length > 1 && (
                    <Button variant="ghost" onClick={() => setArc({ ...arc, parts: arc.parts.filter((_, j) => j !== i) })}>
                      Remove part
                    </Button>
                  )}
                </div>
              </article>
            )
          })}

          <Field label="Ending">
            <textarea className={`${inputClass} h-20`} value={arc.ending} onChange={(e) => setArc({ ...arc, ending: e.target.value })} />
          </Field>

          <div className="rounded-lg bg-slate-50 p-3 text-sm">
            <p className="mb-1 font-medium">Character development</p>
            {changes.length === 0 ? (
              <p className="text-xs text-slate-500">No lasting changes in looks planned.</p>
            ) : (
              <ul className="space-y-1">
                {changes.map(({ c, s }) => (
                  <li key={s.id}>
                    <b>{c.name}</b>, from part {s.fromPart} ({s.label}): {s.changes}{' '}
                    {s.portraitFile ? (
                      <span className="text-green-700">· picture drawn</span>
                    ) : (
                      <a className="text-indigo-700 hover:underline" href={`#/p/${id}/characters`}>
                        · draw this look
                      </a>
                    )}
                  </li>
                ))}
              </ul>
            )}
            <p className="mt-1 text-xs text-slate-500">Edit these on the Characters tab. Panels use the look for their part of the story.</p>
          </div>
        </div>
      )}
    </section>
  )
}
