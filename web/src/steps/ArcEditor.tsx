import { useEffect, useState } from 'react'
import { projects, type ArcPart, type Project, type StoryArc } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, Field, SaveBadge, inputClass, useAutosave, usd } from '../ui'

const paceColour: Record<string, string> = { fast: 'bg-rose-500', medium: 'bg-amber-400', slow: 'bg-sky-400' }
const paceBorder: Record<string, string> = { fast: 'border-l-rose-500', medium: 'border-l-amber-400', slow: 'border-l-sky-400' }
const paces = [
  { key: 'fast', label: 'Fast', about: 'Lots happens in few panels: action, big reveals, cliffhangers, short punchy narration.' },
  { key: 'medium', label: 'Medium', about: 'Steady plot movement, with room for reactions and character moments.' },
  { key: 'slow', label: 'Slow', about: 'Fewer events per panel: builds atmosphere, emotion, training or relationships, and lets tension simmer.' },
]

const blankPart = (n: number): ArcPart => ({ title: `Part ${n}`, pace: 'medium', panels: 10, outline: '', summary: '', beats: '', endsOn: '' })
const hasDetail = (p: ArcPart) => p.beats.trim().length > 0 || p.summary.trim().length > 0
const outlineOf = (p: ArcPart) => p.outline || p.summary

/**
 * The story arc, built in two stages the creator controls:
 * 1. Outline: a short structure (one line per part) to edit, reorder or revise with notes.
 * 2. Details: summary, beats and closing hook, added per part on request and always editable.
 */
export default function ArcEditor({ project, setProject, run }: StepProps) {
  const id = project.id
  const [arc, setArc] = useState<StoryArc | null>(project.arc)
  const [busy, setBusy] = useState<string | null>(null)
  const [open, setOpen] = useState<Record<number, boolean>>({})
  const [note, setNote] = useState('')
  const saveState = useAutosave(arc, (a) => (a ? projects.saveArc(id, a).then(setProject) : Promise.resolve()), arc !== null)

  // A fresh plan from the server replaces the local copy.
  useEffect(() => {
    if (project.arc?.createdAt !== arc?.createdAt) setArc(project.arc)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [project.arc?.createdAt])

  /** Saves local edits first, runs a server action, and takes the arc it returns. */
  async function act(key: string, action: () => Promise<Project>) {
    setBusy(key)
    await run(async () => {
      if (arc) await projects.saveArc(id, arc)
      const p = await action()
      setArc(p.arc)
      return p
    })
    setBusy(null)
  }

  const setPart = (i: number, patch: Partial<ArcPart>) =>
    setArc((a) => (a ? { ...a, parts: a.parts.map((p, j) => (j === i ? { ...p, ...patch } : p)) } : a))
  const setParts = (parts: ArcPart[]) => setArc((a) => (a ? { ...a, parts } : a))
  const move = (i: number, by: number) => {
    if (!arc) return
    const parts = [...arc.parts]
    const [p] = parts.splice(i, 1)
    parts.splice(i + by, 0, p)
    setParts(parts)
  }

  const target = project.fullPanelCount
  const total = arc?.parts.reduce((n, p) => n + (Number(p.panels) || 0), 0) ?? 0
  const secondsPerPanel = (project.wordsPerPanel / 150) * 60
  const mins = (panels: number) => (panels * secondsPerPanel) / 60
  const detailed = arc?.parts.filter(hasDetail).length ?? 0
  const changes = project.characters.flatMap((c) => c.stages.map((s) => ({ c, s })))

  return (
    <section className="mb-6 rounded-xl border border-slate-200 bg-white p-4">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="max-w-2xl">
          <h3 className="font-semibold">Story arc</h3>
          <p className="text-sm text-slate-600">
            <b>1. Outline:</b> shape the structure, one line per part. Edit, reorder, add or remove parts, or ask Opus to
            revise it. <b>2. Details:</b> when you're happy, let Opus add the summary, beats and hook to any part, then edit
            those too. The episode is written from this plan.
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {arc && <SaveBadge state={saveState} />}
          {!arc && (
            <Button
              onClick={() =>
                setArc({
                  logline: '',
                  pacing: '',
                  ending: '',
                  parts: [1, 2, 3].map(blankPart),
                  plannedForPanels: target,
                  costUsd: 0,
                  createdAt: new Date().toISOString(),
                })
              }
            >
              Start a blank outline
            </Button>
          )}
          <Button
            variant={arc ? 'secondary' : 'primary'}
            busy={busy === 'plan'}
            disabled={busy !== null || !project.premise.trim()}
            onClick={() => {
              if (arc && !confirm('Replace the whole outline, and any details, with a new draft?')) return
              act('plan', () => projects.planArc(id))
            }}
          >
            {arc ? 'New draft from scratch' : 'Draft an outline with Opus (~$0.05)'}
          </Button>
        </div>
      </div>

      {arc && (
        <>
          {/* Pacing bar */}
          <div className="mb-1 mt-4 flex h-6 overflow-hidden rounded-md text-[10px] font-medium text-white">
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
          <p className={`mb-3 text-xs ${total === target ? 'text-slate-500' : 'text-amber-700'}`}>
            {arc.parts.length} parts, {total} panels, about {mins(total).toFixed(1)} minutes
            {total !== target && ` (your target is ${target} panels / ${project.targetMinutes} min)`} · {detailed} of{' '}
            {arc.parts.length} parts detailed · planning so far {usd(arc.costUsd)}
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

          <div className="mb-4 grid gap-3 md:grid-cols-2">
            <Field label="Logline">
              <input className={inputClass} value={arc.logline} onChange={(e) => setArc({ ...arc, logline: e.target.value })} />
            </Field>
            <Field label="Ending">
              <input className={inputClass} value={arc.ending} onChange={(e) => setArc({ ...arc, ending: e.target.value })} />
            </Field>
            <div className="md:col-span-2">
              <Field label="Pacing" hint="Where the hook, midpoint twist and climax land, and where the story slows down or speeds up.">
                <textarea className={`${inputClass} h-16`} value={arc.pacing} onChange={(e) => setArc({ ...arc, pacing: e.target.value })} />
              </Field>
            </div>
          </div>

          <h4 className="mb-2 font-semibold">Outline</h4>
          <div className="space-y-3">
            {arc.parts.map((p, i) => {
              const start = arc.parts.slice(0, i).reduce((n, x) => n + Number(x.panels), 0)
              const expanded = open[i] ?? false
              return (
                <article key={i} className={`rounded-lg border border-l-8 border-slate-200 p-3 ${paceBorder[p.pace] ?? ''}`}>
                  <div className="grid items-end gap-2 sm:grid-cols-[auto_1fr_130px_90px_auto]">
                    <span className="pb-2 text-sm font-semibold text-slate-500">Part {i + 1}</span>
                    <Field label="Title">
                      <input className={inputClass} value={p.title} onChange={(e) => setPart(i, { title: e.target.value })} />
                    </Field>
                    <Field label="Story pace">
                      <select className={inputClass} value={p.pace} onChange={(e) => setPart(i, { pace: e.target.value })}>
                        {paces.map((x) => (
                          <option key={x.key} value={x.key}>
                            {x.label}
                          </option>
                        ))}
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
                    <div className="flex gap-1 pb-1">
                      <Button variant="ghost" disabled={i === 0} title="Move up" onClick={() => move(i, -1)}>
                        ↑
                      </Button>
                      <Button variant="ghost" disabled={i === arc.parts.length - 1} title="Move down" onClick={() => move(i, 1)}>
                        ↓
                      </Button>
                    </div>
                  </div>
                  <div className="mt-2">
                    <Field
                      label="What happens (one line)"
                      hint={`Panels ${start + 1} to ${start + Number(p.panels)} · about ${mins(start).toFixed(1)} to ${mins(start + Number(p.panels)).toFixed(1)} min`}
                    >
                      <textarea
                        className={`${inputClass} h-14`}
                        value={outlineOf(p)}
                        onChange={(e) => setPart(i, { outline: e.target.value })}
                      />
                    </Field>
                  </div>

                  <div className="mt-2 flex flex-wrap items-center gap-2">
                    <span
                      className={`rounded-full px-2 py-0.5 text-xs ${hasDetail(p) ? 'bg-green-100 text-green-800' : 'bg-slate-100 text-slate-600'}`}
                    >
                      {hasDetail(p) ? 'Detailed' : 'Outline only'}
                    </span>
                    <Button
                      variant={hasDetail(p) ? 'secondary' : 'primary'}
                      busy={busy === `detail-${i}`}
                      disabled={busy !== null || !outlineOf(p).trim()}
                      onClick={() => {
                        if (hasDetail(p) && !confirm('Replace this part\'s details with new ones?')) return
                        act(`detail-${i}`, () => projects.detailArc(id, [i])).then(() => setOpen((o) => ({ ...o, [i]: true })))
                      }}
                    >
                      {hasDetail(p) ? 'Redo detail' : 'Add detail'}
                    </Button>
                    <Button variant="ghost" onClick={() => setOpen({ ...open, [i]: !expanded })}>
                      {expanded ? 'Hide detail' : hasDetail(p) ? 'Show detail' : 'Write detail myself'}
                    </Button>
                    <span className="flex-1" />
                    <Button
                      variant="ghost"
                      onClick={() => setParts([...arc.parts.slice(0, i + 1), blankPart(i + 2), ...arc.parts.slice(i + 1)])}
                    >
                      Add a part after
                    </Button>
                    {arc.parts.length > 1 && (
                      <Button
                        variant="ghost"
                        onClick={() => {
                          if (confirm(`Remove part ${i + 1}, "${p.title}"?`)) setParts(arc.parts.filter((_, j) => j !== i))
                        }}
                      >
                        Remove
                      </Button>
                    )}
                  </div>

                  {expanded && (
                    <div className="mt-3 space-y-3 border-t border-slate-100 pt-3">
                      <div className="grid gap-3 md:grid-cols-2">
                        <Field label="Summary">
                          <textarea className={`${inputClass} h-28`} value={p.summary} onChange={(e) => setPart(i, { summary: e.target.value })} />
                        </Field>
                        <Field label="Beats (one per line)" hint="The writer must show each of these on the page, in order.">
                          <textarea className={`${inputClass} h-28`} value={p.beats} onChange={(e) => setPart(i, { beats: e.target.value })} />
                        </Field>
                      </div>
                      <Field label="Ends on (hook into the next part)">
                        <input className={inputClass} value={p.endsOn} onChange={(e) => setPart(i, { endsOn: e.target.value })} />
                      </Field>
                    </div>
                  )}
                </article>
              )
            })}
          </div>

          <div className="mt-4 grid gap-4 md:grid-cols-2">
            <div className="rounded-lg border border-dashed border-slate-300 p-3">
              <p className="mb-1 text-sm font-semibold">Ask Opus to revise the outline</p>
              <textarea
                className={`${inputClass} h-20`}
                placeholder="e.g. Move the betrayal earlier, add a part where he loses badly before the climax, make the ending bittersweet."
                value={note}
                onChange={(e) => setNote(e.target.value)}
              />
              <p className="mt-1 text-xs text-slate-500">Parts whose title and line don't change keep their details.</p>
              <Button
                className="mt-2"
                busy={busy === 'revise'}
                disabled={busy !== null || !note.trim()}
                onClick={() => act('revise', () => projects.reviseArc(id, note)).then(() => setNote(''))}
              >
                Revise outline
              </Button>
            </div>
            <div className="rounded-lg border border-dashed border-slate-300 p-3">
              <p className="mb-1 text-sm font-semibold">Happy with the structure?</p>
              <p className="text-sm text-slate-600">
                Add the summary, beats and hook to every part that doesn't have them yet. You can edit them afterwards.
              </p>
              <Button
                variant="primary"
                className="mt-2"
                busy={busy === 'detail-all'}
                disabled={busy !== null || detailed === arc.parts.length}
                onClick={() => act('detail-all', () => projects.detailArc(id))}
              >
                {detailed === arc.parts.length ? 'All parts detailed' : `Add detail to ${arc.parts.length - detailed} parts`}
              </Button>
            </div>
          </div>

          <div className="mt-4 rounded-lg bg-slate-50 p-3 text-sm">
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
        </>
      )}
    </section>
  )
}
