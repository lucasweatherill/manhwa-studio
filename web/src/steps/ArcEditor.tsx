import { useEffect, useState } from 'react'
import { projects, type ArcMoment, type ArcPart, type Episode, type Project, type ReviewNote, type StoryArc } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, Field, SaveBadge, inputClass, useAutosave, usd } from '../ui'
import { statusLabel } from './EpisodeView'
import { PLAN_COST, approx, confirmSpend, episodeCost } from '../costs'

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
  const [compact, setCompact] = useState(false)
  const [partNote, setPartNote] = useState<Record<number, string>>({})
  const [revising, setRevising] = useState<Record<number, boolean>>({})
  const [showHistory, setShowHistory] = useState(false)
  const [voiceOnly, setVoiceOnly] = useState<Record<number, boolean>>({})
  const saveState = useAutosave(arc, (a) => (a ? projects.saveArc(id, a).then(setProject) : Promise.resolve()), arc !== null)

  // A fresh plan from the server replaces the local copy.
  useEffect(() => {
    if (project.arc?.createdAt !== arc?.createdAt) setArc(project.arc)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [project.arc?.createdAt])

  /** Saves local edits first, runs a server action, and takes the arc it returns. */
  async function act(key: string, action: () => Promise<Project>) {
    setBusy(key)
    const ok = await run(async () => {
      if (arc) await projects.saveArc(id, arc)
      const p = await action()
      setArc(p.arc)
      return p
    })
    setBusy(null)
    return ok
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
  const toDetail = arc?.parts.filter((x) => !x.locked && !x.beats.trim()).length ?? 0
  const changes = project.characters.flatMap((c) => c.stages.map((s) => ({ c, s })))

  return (
    <section className="mb-6 rounded-xl border border-slate-200 bg-white p-4" data-help="plan-arc">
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
          {project.arcHistory.length > 0 && (
            <>
              <Button
                variant="secondary"
                busy={busy === 'undo'}
                disabled={busy !== null}
                title={`Go back to: ${project.arcHistory[0].label ?? 'previous version'}`}
                onClick={() => act('undo', () => projects.restoreArc(id, 0))}
              >
                ↶ Undo last change
              </Button>
              <Button variant="ghost" onClick={() => setShowHistory(!showHistory)}>
                {showHistory ? 'Hide versions' : `Versions (${project.arcHistory.length})`}
              </Button>
            </>
          )}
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
            {arc ? `New draft from scratch (~${approx(PLAN_COST.draft)})` : `Draft an outline with Opus (~${approx(PLAN_COST.draft)})`}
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
            {total !== target && (
              <Button
                variant="ghost"
                className="ml-2"
                busy={busy === 'fit'}
                disabled={busy !== null}
                title="Scales the unlocked parts' panel counts so the total matches your target length."
                onClick={() => act('fit', () => projects.fitArc(id))}
              >
                Fit panels to my target
              </Button>
            )}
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

          {showHistory && (
            <div className="mb-4 rounded-lg border border-slate-200 bg-slate-50 p-3">
              <p className="mb-1 text-sm font-semibold">Earlier versions</p>
              <p className="mb-2 text-xs text-slate-500">
                A copy is kept before every Opus draft, revision or detail pass, every fit and every restore (the last 20).
                Restoring one also keeps a copy of the current plan, so nothing is lost.
              </p>
              <ul className="divide-y divide-slate-200">
                {project.arcHistory.map((h, k) => (
                  <li key={k} className="flex flex-wrap items-center gap-3 py-1.5 text-sm">
                    <span className="w-40 text-slate-500">{h.savedAt ? new Date(h.savedAt).toLocaleString() : ''}</span>
                    <span className="flex-1">
                      {h.label ?? 'Saved version'} · {h.parts.length} parts, {h.parts.reduce((n, x) => n + Number(x.panels), 0)} panels
                    </span>
                    <Button
                      variant="ghost"
                      busy={busy === `restore-${k}`}
                      disabled={busy !== null}
                      onClick={() => act(`restore-${k}`, () => projects.restoreArc(id, k))}
                    >
                      Restore
                    </Button>
                  </li>
                ))}
              </ul>
            </div>
          )}

          <div className="mb-4 grid gap-3 md:grid-cols-2" data-help="plan-logline">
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

          <Timeline project={project} arc={arc} setArc={setArc} busy={busy} act={act} mins={mins} />

          <div className="mb-2 flex flex-wrap items-center justify-between gap-2" data-help="plan-outline">
            <h4 className="font-semibold">Outline</h4>
            <div className="flex rounded-lg border border-slate-200 text-sm">
              {[
                [true, 'Compact'],
                [false, 'Full'],
              ].map(([v, label]) => (
                <button
                  key={String(label)}
                  className={`px-3 py-1 ${compact === v ? 'bg-indigo-600 text-white' : 'text-slate-600 hover:bg-slate-50'} rounded-lg`}
                  onClick={() => setCompact(v as boolean)}
                >
                  {label as string}
                </button>
              ))}
            </div>
          </div>

          {compact ? (
            <table className="w-full text-sm">
              <thead>
                <tr className="text-left text-xs text-slate-500">
                  <th className="py-1 pr-2">#</th>
                  <th className="pr-2">Title</th>
                  <th className="pr-2">Pace</th>
                  <th className="pr-2">Panels</th>
                  <th className="pr-2">What happens</th>
                  <th className="pr-2">Detail</th>
                  <th>Episode</th>
                </tr>
              </thead>
              <tbody>
                {arc.parts.map((p, i) => {
                  const ep = project.partEpisodes[String(i + 1)]
                  return (
                    <tr
                      key={i}
                      className="cursor-pointer border-t border-slate-100 align-top hover:bg-slate-50"
                      onClick={() => {
                        setCompact(false)
                        setOpen((o) => ({ ...o, [i]: true }))
                      }}
                    >
                      <td className="py-1.5 pr-2 font-semibold text-slate-500">
                        {i + 1}
                        {p.locked && ' 🔒'}
                      </td>
                      <td className="pr-2 font-medium">{p.title}</td>
                      <td className="pr-2">
                        <span className={`inline-block h-3 w-3 rounded ${paceColour[p.pace] ?? 'bg-slate-400'}`} /> {p.pace}
                      </td>
                      <td className="pr-2">{p.panels}</td>
                      <td className="pr-2 text-slate-600">{outlineOf(p)}</td>
                      <td className="pr-2">{hasDetail(p) ? '✓' : ''}</td>
                      <td className="whitespace-nowrap">{ep ? statusLabel[ep.status] ?? ep.status : ''}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          ) : (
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
                      <Button
                        variant={p.locked ? 'primary' : 'ghost'}
                        title={p.locked ? 'Locked: Opus will not change this part. Click to unlock.' : 'Lock this part so Opus keeps it exactly as it is'}
                        onClick={() => setPart(i, { locked: !p.locked })}
                      >
                        {p.locked ? '🔒' : '🔓'}
                      </Button>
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
                      disabled={busy !== null || !outlineOf(p).trim() || p.locked}
                      title={p.locked ? 'Unlock this part to let Opus change it' : undefined}
                      onClick={() => {
                        if (hasDetail(p) && !confirm('Replace this part\'s details with new ones?')) return
                        act(`detail-${i}`, () => projects.detailArc(id, [i])).then(() => setOpen((o) => ({ ...o, [i]: true })))
                      }}
                    >
                      {hasDetail(p) ? 'Redo detail' : 'Add detail'} (~{approx(PLAN_COST.detail(1))})
                    </Button>
                    <Button
                      variant="ghost"
                      disabled={p.locked}
                      title={p.locked ? 'Unlock this part to let Opus change it' : 'Tell Opus what to change in just this part'}
                      onClick={() => setRevising({ ...revising, [i]: !revising[i] })}
                    >
                      Revise this part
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

                  {revising[i] && !p.locked && (
                    <div className="mt-2 rounded-md border border-dashed border-indigo-300 bg-indigo-50/40 p-2">
                      <textarea
                        className={`${inputClass} h-16`}
                        placeholder="e.g. Make this part darker, have her betray him here instead of helping, add a fight in the subway."
                        value={partNote[i] ?? ''}
                        onChange={(e) => setPartNote({ ...partNote, [i]: e.target.value })}
                      />
                      <div className="mt-1 flex flex-wrap items-center gap-2">
                        <Button
                          variant="primary"
                          busy={busy === `revise-${i}`}
                          disabled={busy !== null || !(partNote[i] ?? '').trim()}
                          onClick={() =>
                            act(`revise-${i}`, () => projects.revisePart(id, i, partNote[i] ?? '')).then((ok) => {
                              if (!ok) return
                              setPartNote({ ...partNote, [i]: '' })
                              setRevising({ ...revising, [i]: false })
                            })
                          }
                        >
                          Revise part {i + 1} (~{approx(PLAN_COST.revisePart)})
                        </Button>
                        <span className="text-xs text-slate-500">
                          Only this part changes{hasDetail(p) ? ', including its summary, beats and hook' : ''}. The other parts and
                          the panel count stay as they are. Undo brings it back.
                        </span>
                      </div>
                    </div>
                  )}

                  <MakePart
                    projectId={id}
                    n={i + 1}
                    panels={Number(p.panels)}
                    ep={project.partEpisodes[String(i + 1)]}
                    voiceOnly={voiceOnly[i] ?? false}
                    setVoiceOnly={(v) => setVoiceOnly({ ...voiceOnly, [i]: v })}
                    busy={busy}
                    canMake={hasDetail(p) && project.characters.length > 0 && !!project.chosenStyle}
                    make={(newStory) =>
                      act(`make-${i}`, () => projects.startEpisode(id, 'test', voiceOnly[i] ?? false, newStory, i + 1))
                    }
                  />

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
          )}

          <div className="mt-4 grid gap-4 md:grid-cols-2">
            <div className="rounded-lg border border-dashed border-slate-300 p-3">
              <p className="mb-1 text-sm font-semibold">Ask Opus to revise the outline</p>
              <textarea
                className={`${inputClass} h-20`}
                placeholder="e.g. Move the betrayal earlier, add a part where he loses badly before the climax, make the ending bittersweet."
                value={note}
                onChange={(e) => setNote(e.target.value)}
              />
              <p className="mt-1 text-xs text-slate-500">
                Parts whose title and line don't change keep their details. Locked parts (🔒) are never changed.
              </p>
              <Button
                className="mt-2"
                busy={busy === 'revise'}
                disabled={busy !== null || !note.trim()}
                onClick={() => act('revise', () => projects.reviseArc(id, note)).then(() => setNote(''))}
              >
                Revise outline (~{approx(PLAN_COST.revise)})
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
                disabled={busy !== null || toDetail === 0}
                onClick={() => act('detail-all', () => projects.detailArc(id))}
              >
                {toDetail === 0 ? 'All unlocked parts detailed' : `Add detail to ${toDetail} part${toDetail === 1 ? '' : 's'} (~${approx(PLAN_COST.detail(toDetail))})`}
              </Button>
            </div>
          </div>

          <Editor project={project} arc={arc} busy={busy} act={act} />

          <MakeAllParts project={project} setProject={setProject} run={run} />

          <StoryBible project={project} setProject={setProject} run={run} />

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

/** Makes one part on its own, as a video or an MP3, and shows how far it has got. */
function MakePart(props: {
  projectId: string
  n: number
  panels: number
  ep: Episode | undefined
  voiceOnly: boolean
  setVoiceOnly: (v: boolean) => void
  busy: string | null
  canMake: boolean
  make: (newStory: boolean) => Promise<unknown>
}) {
  const { projectId, n, panels, ep, voiceOnly, setVoiceOnly, busy, canMake, make } = props
  const running = ep?.isRunning ?? false
  const done = ep?.status === 'done'
  return (
    <div className="mt-2 flex flex-wrap items-center gap-2 rounded-md bg-slate-50 px-2 py-1.5 text-sm">
      <span className="font-medium">Make this part:</span>
      <label className="flex items-center gap-1">
        <input type="radio" checked={!voiceOnly} onChange={() => setVoiceOnly(false)} /> Video
      </label>
      <label className="flex items-center gap-1">
        <input type="radio" checked={voiceOnly} onChange={() => setVoiceOnly(true)} /> Voice only (MP3)
      </label>
      <Button
        variant="secondary"
        busy={busy === `make-${n - 1}`}
        disabled={busy !== null || running || !canMake}
        title={canMake ? undefined : 'Needs detail for this part, a chosen art style and at least one character'}
        onClick={async () => {
          if (ep || (await confirmSpend(episodeCost(panels, voiceOnly), `Make part ${n}`))) make(false)
        }}
      >
        {ep ? (voiceOnly !== ep.audioOnly ? (voiceOnly ? 'Make the MP3' : 'Make the video') : 'Make again') : 'Make part ' + n}
        {!ep && ` (~${approx(episodeCost(panels, voiceOnly))})`}
      </Button>
      {ep && !running && (
        <Button
          variant="ghost"
          disabled={busy !== null}
          title="Rewrites this part's story and redraws it, instead of reusing what was made before"
          onClick={() => {
            if (confirm('Write this part again from scratch? Its pictures and narration will be made again too.')) make(true)
          }}
        >
          Write it again
        </Button>
      )}
      {ep && (
        <span className={`text-xs ${ep.status === 'failed' ? 'text-red-700' : 'text-slate-600'}`}>
          {statusLabel[ep.status] ?? ep.status}
          {running && ep.progress && `: ${ep.progress}`}
          {done && ` · ${usd(ep.costUsd)}`}
        </span>
      )}
      {ep && (
        <a className="text-xs text-indigo-700 hover:underline" href={`#/p/${projectId}/episode?part=${n}`}>
          {done ? 'Watch or listen' : 'View'}
        </a>
      )}
    </div>
  )
}

/**
 * Facts each written part established (names, ranks, powers, items, who knows what). Filled in automatically when a
 * part's story is written; the writer of every later part is given them so the story stays consistent.
 */
function StoryBible({ project, setProject, run }: StepProps) {
  const id = project.id
  const parts = project.arc?.parts ?? []
  const [text, setText] = useState<Record<string, string>>(() =>
    Object.fromEntries(Object.entries(project.bible ?? {}).map(([k, v]) => [k, v.join('\n')])),
  )
  const [busy, setBusy] = useState<number | null>(null)
  const serverText = JSON.stringify(project.bible ?? {})
  // Facts collected on the server (after a part is written) replace the local copy.
  useEffect(() => {
    setText(Object.fromEntries(Object.entries(project.bible ?? {}).map(([k, v]) => [k, v.join('\n')])))
  }, [serverText])
  const saveState = useAutosave(
    text,
    async (t) => {
      let latest: Project | null = null
      for (const [k, v] of Object.entries(t)) {
        const facts = v.split('\n').map((x) => x.trim()).filter(Boolean)
        if (JSON.stringify(facts) !== JSON.stringify(project.bible?.[k] ?? [])) latest = await projects.saveBible(id, Number(k), facts)
      }
      if (latest) setProject(latest)
    },
    true,
  )
  const total = Object.values(project.bible ?? {}).reduce((n, v) => n + v.length, 0)
  const written = (n: number) =>
    (project.partEpisodes[String(n)]?.panels.length ?? 0) > 0 || (project.episode?.panels.some((q) => q.part === n) ?? false)

  return (
    <details className="mt-4 rounded-lg border border-slate-200 p-3 text-sm" open={total > 0}>
      <summary className="cursor-pointer font-medium">
        Story bible <span className="font-normal text-slate-500">· {total} facts</span>
      </summary>
      <div className="mt-2 flex flex-wrap items-center justify-between gap-2">
        <p className="max-w-3xl text-xs text-slate-500">
          After each part is written, the facts it sets up (names, ranks, powers, items, injuries, who knows what) are noted
          here, for about $0.002. The writer of every later part gets them, so part 9 doesn't contradict part 2. Parts only see facts
          from earlier parts. Edit freely, one fact per line.
        </p>
        <SaveBadge state={saveState} />
      </div>
      <div className="mt-2 space-y-2">
        {parts.map((p, i) => {
          const n = i + 1
          const key = String(n)
          return (
            <div key={n} className="grid gap-2 md:grid-cols-[180px_1fr]">
              <div>
                <p className="font-medium">
                  Part {n}: {p.title}
                </p>
                {written(n) && (
                  <button
                    className="text-xs text-indigo-700 hover:underline disabled:opacity-50"
                    disabled={busy !== null}
                    onClick={async () => {
                      setBusy(n)
                      await run(() => projects.collectBible(id, n))
                      setBusy(null)
                    }}
                  >
                    {busy === n ? 'Reading the part...' : text[key]?.trim() ? 'Collect again from the story' : 'Collect from the story'}
                  </button>
                )}
              </div>
              <textarea
                className={`${inputClass} h-20 text-xs`}
                placeholder={written(n) ? 'No facts yet.' : 'Filled in when this part is written.'}
                value={text[key] ?? ''}
                onChange={(e) => setText({ ...text, [key]: e.target.value })}
              />
            </div>
          )
        })}
      </div>
    </details>
  )
}

/** Makes every unfinished part in a row; pauses at the free voice model's daily limit and carries on after it resets. */
function MakeAllParts({ project, run }: StepProps) {
  const id = project.id
  const q = project.queue
  const [audioOnly, setAudioOnly] = useState(q?.audioOnly ?? false)
  const [busy, setBusy] = useState(false)
  const parts = project.arc?.parts ?? []
  const toMake = parts
    .map((p, i) => ({ p, n: i + 1, ep: project.partEpisodes[String(i + 1)] }))
    .filter(({ ep }) => !(ep && ep.status === 'done' && (audioOnly ? ep.audioFile ?? ep.videoFile : ep.videoFile)))
  const panels = toMake.reduce((t, x) => t + Number(x.p.panels), 0)
  const undetailed = toMake.filter((x) => !hasDetail(x.p)).map((x) => x.n)
  const active = q?.status === 'running' || q?.status === 'waiting'
  const days = Math.ceil(panels / 50)

  async function act(action: () => Promise<Project>) {
    setBusy(true)
    await run(action)
    setBusy(false)
  }

  return (
    <div className="mt-4 rounded-lg border border-indigo-200 bg-indigo-50/40 p-3 text-sm" data-help="plan-makeall">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="max-w-3xl">
          <p className="font-semibold">Make all parts</p>
          <p className="text-slate-600">
            Makes every part that isn't finished yet, one after another, reusing anything already made. If OpenRouter's daily limit
            on the free voice model is reached, it pauses and tries again every hour, carrying on by itself once the limit
            resets, as long as the app is running.
          </p>
        </div>
        {!active && (
          <div className="flex rounded-lg border border-slate-200 bg-white">
            {[
              [false, 'Video'],
              [true, 'Voice only (MP3)'],
            ].map(([v, label]) => (
              <button
                key={String(label)}
                className={`rounded-lg px-3 py-1 ${audioOnly === v ? 'bg-indigo-600 text-white' : 'text-slate-600 hover:bg-slate-50'}`}
                onClick={() => setAudioOnly(v as boolean)}
              >
                {label as string}
              </button>
            ))}
          </div>
        )}
      </div>

      {!active && (
        <div className="mt-2 flex flex-wrap items-center gap-3">
          <Button
            variant="primary"
            busy={busy}
            disabled={busy || toMake.length === 0}
            onClick={async () => {
              const total = toMake.reduce((t, x) => t + episodeCost(Number(x.p.panels), audioOnly), 0)
              if (!(await confirmSpend(total, `Make ${toMake.length} part${toMake.length === 1 ? '' : 's'} (${panels} panels)`, true))) return
              act(() => projects.startQueue(id, audioOnly))
            }}
          >
            {toMake.length === 0
              ? 'Every part is made'
              : `Make ${toMake.length} part${toMake.length === 1 ? '' : 's'} (~${approx(toMake.reduce((t, x) => t + episodeCost(Number(x.p.panels), audioOnly), 0))})`}
          </Button>
          {toMake.length > 0 && (
            <span className="text-xs text-slate-500">
              {panels} panels, so {panels} voice recordings
              {days > 1 && `: about ${days} days on the free voice model's ~50 a day (1,000 a day once you've bought $10 of OpenRouter credit)`}
              .
            </span>
          )}
          {undetailed.length > 0 && (
            <span className="text-xs text-amber-700">
              Parts {undetailed.join(', ')} have no detail, so they'll be written from their one-line outline.
            </span>
          )}
        </div>
      )}

      {q && (
        <div className="mt-3 rounded-md bg-white p-2">
          <div className="flex flex-wrap items-center gap-2">
            <span
              className={`rounded-full px-2 py-0.5 text-xs font-medium ${
                q.status === 'running'
                  ? 'bg-indigo-100 text-indigo-800'
                  : q.status === 'waiting'
                    ? 'bg-amber-100 text-amber-800'
                    : q.status === 'done'
                      ? 'bg-green-100 text-green-800'
                      : q.status === 'failed'
                        ? 'bg-red-100 text-red-800'
                        : 'bg-slate-100 text-slate-700'
              }`}
            >
              {{ running: 'Making', waiting: 'Paused for the limit', done: 'Finished', stopped: 'Stopped', failed: 'Stopped on an error' }[q.status]}
            </span>
            <span className="text-xs text-slate-600">
              {q.done.length} of {q.parts.length} parts made{q.audioOnly ? ' (voice only)' : ''}
            </span>
            <span className="flex-1" />
            {q.status === 'waiting' && (
              <Button variant="secondary" busy={busy} disabled={busy} onClick={() => act(() => projects.resumeQueue(id))}>
                Try now
              </Button>
            )}
            {active && (
              <Button variant="ghost" disabled={busy} onClick={() => act(() => projects.stopQueue(id))}>
                Stop
              </Button>
            )}
          </div>
          <div className="mt-2 flex h-2 overflow-hidden rounded bg-slate-200">
            {q.parts.map((n) => (
              <div
                key={n}
                title={`Part ${n}`}
                className={`flex-1 border-r border-white ${
                  q.done.includes(n) ? 'bg-green-500' : n === q.current && q.status === 'running' ? 'animate-pulse bg-indigo-500' : ''
                }`}
              />
            ))}
          </div>
          <p className="mt-1 text-xs text-slate-600">
            {q.message}
            {q.status === 'running' && project.partEpisodes[String(q.current)]?.isRunning &&
              ` · ${project.partEpisodes[String(q.current)].progress}`}
            {q.status === 'waiting' && q.resumeAt && ` Next try at ${new Date(q.resumeAt).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })}.`}
          </p>
        </div>
      )}
    </div>
  )
}

const kindLabel: Record<string, string> = {
  pacing: 'Pacing',
  structure: 'Structure',
  character: 'Character',
  'setup-payoff': 'Setup and payoff',
  stakes: 'Stakes',
  clarity: 'Clarity',
  other: 'Note',
}

/** Opus as a story editor: notes on the plan without changing it. Apply notes one at a time, together, or dismiss them. */
function Editor(props: {
  project: Project
  arc: StoryArc
  busy: string | null
  act: (key: string, action: () => Promise<Project>) => Promise<boolean>
}) {
  const { project, arc, busy, act } = props
  const id = project.id
  const review = project.review
  const [picked, setPicked] = useState<Record<string, boolean>>({})
  const [showClosed, setShowClosed] = useState(false)
  const open = review?.notes.filter((n) => n.state === 'open') ?? []
  const closed = review?.notes.filter((n) => n.state !== 'open') ?? []
  const chosen = open.filter((n) => picked[n.id])
  const partLocked = (n: ReviewNote) => n.part > 0 && (arc.parts[n.part - 1]?.locked ?? false)
  const noteText = (n: ReviewNote) => `${n.part > 0 ? `Part ${n.part}: ` : ''}${n.issue} Fix: ${n.suggestion}`

  /** One note about one part revises just that part; anything else revises the whole outline with the notes as the brief. */
  async function apply(notes: ReviewNote[], key: string) {
    const parts = [...new Set(notes.map((n) => n.part))]
    const onePart = parts.length === 1 && parts[0] > 0 && !partLocked(notes[0])
    const ok = await act(key, async () => {
      if (onePart) await projects.revisePart(id, parts[0] - 1, notes.map((n) => `${n.issue} Fix: ${n.suggestion}`).join('\n'))
      else await projects.reviseArc(id, "Apply these notes from the story editor:\n" + notes.map(noteText).join('\n'))
      return projects.setNoteStates(id, Object.fromEntries(notes.map((n) => [n.id, 'applied'])))
    })
    if (ok) setPicked({})
  }
  const setState = (n: ReviewNote, state: string) => act(`note-${n.id}`, () => projects.setNoteStates(id, { [n.id]: state }))

  return (
    <div className="mt-4 rounded-lg border border-slate-200 p-3 text-sm" data-help="plan-editor">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="max-w-3xl">
          <p className="font-semibold">Ask the editor</p>
          <p className="text-slate-600">
            Opus reads the whole plan as a story editor and points out slow stretches, a weak hook or midpoint, loose threads,
            setups with no payoff and flat stakes. It changes nothing: you choose which notes to apply.
          </p>
        </div>
        <Button
          variant={review ? 'secondary' : 'primary'}
          busy={busy === 'review'}
          disabled={busy !== null}
          onClick={() => act('review', () => projects.reviewArc(id))}
        >
          {review ? 'Review again' : 'Review my plan'} (~{approx(PLAN_COST.review)})
        </Button>
      </div>

      {review && (
        <div className="mt-3 space-y-2">
          <p className="rounded-md bg-slate-50 p-2 text-slate-700">
            {review.summary}{' '}
            <span className="text-xs text-slate-500">
              (reviewed {new Date(review.createdAt).toLocaleString()}; part numbers are as they were then)
            </span>
          </p>
          {open.length === 0 && <p className="text-xs text-slate-500">No open notes.</p>}
          {open.map((n) => (
            <div
              key={n.id}
              className={`flex gap-3 rounded-md border p-2 ${n.severity === 'big' ? 'border-rose-200 bg-rose-50/50' : 'border-slate-200'}`}
            >
              <input
                type="checkbox"
                className="mt-1"
                checked={picked[n.id] ?? false}
                disabled={partLocked(n)}
                onChange={(e) => setPicked({ ...picked, [n.id]: e.target.checked })}
              />
              <div className="flex-1">
                <p className="text-xs font-medium text-slate-500">
                  {n.severity === 'big' ? 'Big · ' : ''}
                  {kindLabel[n.kind] ?? n.kind} · {n.part > 0 ? `Part ${n.part}${arc.parts[n.part - 1] ? `: ${arc.parts[n.part - 1].title}` : ''}` : 'Whole story'}
                  {partLocked(n) && ' 🔒'}
                </p>
                <p>{n.issue}</p>
                <p className="text-slate-600">
                  <b>Suggestion:</b> {n.suggestion}
                </p>
              </div>
              <div className="flex shrink-0 flex-col gap-1">
                <Button
                  variant="secondary"
                  busy={busy === `apply-${n.id}`}
                  disabled={busy !== null || partLocked(n)}
                  title={
                    partLocked(n)
                      ? `Part ${n.part} is locked. Unlock it to apply this note.`
                      : n.part > 0
                      ? `Revises part ${n.part} only (~${approx(PLAN_COST.revisePart)})`
                      : `Revises the outline around it (~${approx(PLAN_COST.revise)}); locked parts stay as they are`
                  }
                  onClick={() => apply([n], `apply-${n.id}`)}
                >
                  Apply
                </Button>
                <Button variant="ghost" disabled={busy !== null} onClick={() => setState(n, 'dismissed')}>
                  Dismiss
                </Button>
              </div>
            </div>
          ))}
          {open.length > 1 && (
            <div className="flex flex-wrap items-center gap-2">
              <Button
                variant="primary"
                busy={busy === 'apply-picked'}
                disabled={busy !== null || chosen.length === 0}
                onClick={() => apply(chosen, 'apply-picked')}
              >
                Apply {chosen.length || ''} selected together
              </Button>
              <span className="text-xs text-slate-500">
                Notes about one part revise just that part; a mix revises the outline in one pass. Undo brings back the old plan.
              </span>
            </div>
          )}
          {closed.length > 0 && (
            <div>
              <button className="text-xs text-indigo-700 hover:underline" onClick={() => setShowClosed(!showClosed)}>
                {showClosed ? 'Hide' : 'Show'} {closed.length} applied or dismissed
              </button>
              {showClosed && (
                <ul className="mt-1 space-y-1">
                  {closed.map((n) => (
                    <li key={n.id} className="flex items-center gap-2 text-xs text-slate-500">
                      <span className="w-16">{n.state === 'applied' ? '✓ Applied' : 'Dismissed'}</span>
                      <span className="flex-1">{noteText(n)}</span>
                      <button className="text-indigo-700 hover:underline" onClick={() => setState(n, 'open')}>
                        Reopen
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          )}
        </div>
      )}
    </div>
  )
}

const momentKinds: Record<string, { label: string; colour: string; icon: string }> = {
  hook: { label: 'Hook', colour: 'bg-indigo-500', icon: '★' },
  reveal: { label: 'Reveal', colour: 'bg-violet-500', icon: '!' },
  twist: { label: 'Twist', colour: 'bg-fuchsia-500', icon: '↯' },
  fight: { label: 'Fight', colour: 'bg-rose-500', icon: '⚔' },
  romance: { label: 'Romance', colour: 'bg-pink-400', icon: '♥' },
  loss: { label: 'Loss', colour: 'bg-slate-600', icon: '✝' },
  'power-up': { label: 'Power-up', colour: 'bg-sky-500', icon: '▲' },
  climax: { label: 'Climax', colour: 'bg-amber-500', icon: '◆' },
  other: { label: 'Other', colour: 'bg-slate-400', icon: '•' },
}
const stageShades = ['bg-slate-200', 'bg-emerald-200', 'bg-teal-300', 'bg-cyan-300', 'bg-sky-300']

/**
 * The whole story on one strip, to the same scale: parts, key moments, each character's looks and what's been made.
 * Long stretches with no key moment are shaded so pacing gaps show up before anything is written.
 */
function Timeline(props: {
  project: Project
  arc: StoryArc
  setArc: (a: StoryArc) => void
  busy: string | null
  act: (key: string, action: () => Promise<Project>) => Promise<boolean>
  mins: (panels: number) => number
}) {
  const { project, arc, setArc, busy, act, mins } = props
  const [editing, setEditing] = useState(false)
  const total = Math.max(1, arc.parts.reduce((n, p) => n + Number(p.panels), 0))
  const starts = arc.parts.map((_, i) => arc.parts.slice(0, i).reduce((n, x) => n + Number(x.panels), 0))
  const pct = (panels: number) => `${(panels / total) * 100}%`
  const moments = arc.moments ?? []

  // Spread several moments in one part across it, in order.
  const placed = moments.map((m, k) => {
    const i = Math.min(Math.max(1, m.part), arc.parts.length) - 1
    const same = moments.filter((x) => x.part === m.part)
    const idx = same.indexOf(m)
    const at = starts[i] + (Number(arc.parts[i].panels) * (idx + 1)) / (same.length + 1)
    return { m, k, at }
  })
  // Quiet stretches: gaps with no key moment longer than 2 minutes and a fifth of the story.
  const totalMin = mins(total)
  const points = [0, ...placed.map((x) => x.at).sort((a, b) => a - b), total]
  const gaps =
    moments.length === 0
      ? []
      : points
          .slice(1)
          .map((b, j) => ({ a: points[j], b }))
          .filter(({ a, b }) => mins(b - a) > Math.max(2, totalMin / 5))

  const tickEvery = totalMin > 120 ? 30 : totalMin > 40 ? 10 : totalMin > 12 ? 5 : 1
  const ticks = Array.from({ length: Math.floor(totalMin / tickEvery) + 1 }, (_, k) => k * tickEvery)
  const setMoments = (ms: ArcMoment[]) => setArc({ ...arc, moments: ms })

  const row = (label: string, content: React.ReactNode, hint?: string) => (
    <div className="grid grid-cols-[150px_1fr] items-center gap-2">
      <span className="truncate text-xs font-medium text-slate-600" title={hint ?? label}>
        {label}
      </span>
      <div className="relative h-7 overflow-hidden rounded bg-slate-50">{content}</div>
    </div>
  )

  return (
    <div className="mb-4 rounded-lg border border-slate-200 p-3" data-help="plan-timeline">
      <div className="mb-2 flex flex-wrap items-start justify-between gap-2">
        <div className="max-w-3xl">
          <p className="font-semibold">Timeline</p>
          <p className="text-xs text-slate-500">
            The whole story to scale: where the key moments land, when each character's look changes, and what's made. Shaded
            stretches have no key moment for a while, which is where viewers tend to drop off.
          </p>
        </div>
        <div className="flex gap-2">
          <Button variant="ghost" onClick={() => setEditing(!editing)}>
            {editing ? 'Done editing moments' : 'Edit moments'}
          </Button>
          <Button
            variant="secondary"
            busy={busy === 'moments'}
            disabled={busy !== null}
            onClick={() => {
              if (moments.length > 0 && !confirm('Replace the key moments with ones found in the current plan?')) return
              act('moments', () => projects.findMoments(project.id))
            }}
          >
            {moments.length ? 'Find again' : 'Find key moments'} (~{approx(PLAN_COST.moments)})
          </Button>
        </div>
      </div>

      <div className="space-y-1">
        {/* Minute ruler */}
        <div className="grid grid-cols-[150px_1fr] gap-2">
          <span />
          <div className="relative h-4 text-[10px] text-slate-400">
            {ticks.map((t) => (
              <span key={t} className="absolute -translate-x-1/2" style={{ left: `${(t / Math.max(0.01, totalMin)) * 100}%` }}>
                {t}m
              </span>
            ))}
          </div>
        </div>

        {row(
          'Parts',
          arc.parts.map((p, i) => (
            <div
              key={i}
              title={`Part ${i + 1}: ${p.title} (${p.pace}, ${p.panels} panels, ${mins(starts[i]).toFixed(1)} to ${mins(starts[i] + Number(p.panels)).toFixed(1)} min)`}
              className={`absolute top-0 flex h-full items-center justify-center truncate border-r border-white px-1 text-[10px] font-medium text-white ${paceColour[p.pace] ?? 'bg-slate-400'}`}
              style={{ left: pct(starts[i]), width: pct(Number(p.panels)) }}
            >
              {i + 1}. {p.title}
            </div>
          )),
        )}

        {row(
          'Key moments',
          <>
            {gaps.map((g, j) => (
              <div
                key={j}
                title={`No key moment from about ${mins(g.a).toFixed(1)} to ${mins(g.b).toFixed(1)} min`}
                className="absolute top-0 h-full bg-[repeating-linear-gradient(45deg,#fde68a,#fde68a_4px,#fffbeb_4px,#fffbeb_8px)]"
                style={{ left: pct(g.a), width: pct(g.b - g.a) }}
              />
            ))}
            {placed.map(({ m, k, at }) => {
              const kind = momentKinds[m.kind] ?? momentKinds.other
              return (
                <span
                  key={k}
                  title={`${kind.label}, part ${m.part}: ${m.label}`}
                  className={`absolute top-1 flex h-5 w-5 -translate-x-1/2 items-center justify-center rounded-full text-[11px] font-bold text-white shadow ${kind.colour}`}
                  style={{ left: pct(at) }}
                >
                  {kind.icon}
                </span>
              )
            })}
            {moments.length === 0 && (
              <span className="absolute inset-0 flex items-center px-2 text-xs text-slate-400">
                No key moments yet. Find them, or add your own.
              </span>
            )}
          </>,
        )}

        {project.characters.map((c) => {
          const stages = [...c.stages].sort((a, b) => a.fromPart - b.fromPart)
          const segs = [
            { from: 1, label: 'Starting look', drawn: !!c.portraitFile },
            ...stages.map((s) => ({ from: s.fromPart, label: s.label, drawn: !!s.portraitFile })),
          ]
          return (
            <div key={c.id}>
              {row(
                c.name,
                segs.map((s, k) => {
                  const a = starts[Math.min(Math.max(1, s.from), arc.parts.length) - 1] ?? 0
                  const next = segs[k + 1]
                  const b = next ? starts[Math.min(Math.max(1, next.from), arc.parts.length) - 1] ?? total : total
                  return (
                    <div
                      key={k}
                      title={`${c.name}: ${s.label}, from part ${s.from}${s.drawn ? '' : ' (no picture yet)'}`}
                      className={`absolute top-0 flex h-full items-center truncate border-r-2 border-white px-1 text-[10px] text-slate-800 ${stageShades[k % stageShades.length]}`}
                      style={{ left: pct(a), width: pct(Math.max(0, b - a)) }}
                    >
                      {s.drawn ? '' : '⚠ '}
                      {s.label}
                    </div>
                  )
                }),
                `${c.name}'s looks over the story`,
              )}
            </div>
          )
        })}

        {row(
          'Made',
          arc.parts.map((p, i) => {
            const ep = project.partEpisodes[String(i + 1)]
            const colour = ep?.status === 'done' ? 'bg-green-500' : ep?.isRunning ? 'animate-pulse bg-indigo-400' : ep?.status === 'failed' ? 'bg-red-400' : ''
            return (
              <div
                key={i}
                title={`Part ${i + 1}: ${ep ? statusLabel[ep.status] ?? ep.status : 'not made'}`}
                className={`absolute top-1.5 h-4 border-r border-white ${colour}`}
                style={{ left: pct(starts[i]), width: pct(Number(p.panels)) }}
              />
            )
          }),
        )}
      </div>

      <div className="mt-2 flex flex-wrap gap-3 text-[11px] text-slate-600">
        {Object.entries(momentKinds).map(([k, v]) => (
          <span key={k} className="flex items-center gap-1">
            <span className={`flex h-4 w-4 items-center justify-center rounded-full text-[10px] text-white ${v.colour}`}>{v.icon}</span>
            {v.label}
          </span>
        ))}
        <span className="flex items-center gap-1">
          <span className="h-3 w-5 bg-[repeating-linear-gradient(45deg,#fde68a,#fde68a_4px,#fffbeb_4px,#fffbeb_8px)]" /> Quiet stretch
        </span>
        <span>⚠ look not drawn yet</span>
      </div>

      {gaps.length > 0 && (
        <p className="mt-2 text-xs text-amber-800">
          {gaps.map((g) => `${mins(g.a).toFixed(1)} to ${mins(g.b).toFixed(1)} min`).join(', ')}: nothing big happens for a while.
          Consider a reveal, fight or twist there, or shortening those parts. "Ask the editor" can suggest one.
        </p>
      )}

      {editing && (
        <div className="mt-3 space-y-1 border-t border-slate-100 pt-2">
          {moments.map((m, k) => (
            <div key={k} className="grid grid-cols-[110px_120px_1fr_auto] gap-2">
              <select
                className={inputClass}
                value={m.part}
                onChange={(e) => setMoments(moments.map((x, j) => (j === k ? { ...x, part: Number(e.target.value) } : x)))}
              >
                {arc.parts.map((_, i) => (
                  <option key={i} value={i + 1}>
                    Part {i + 1}
                  </option>
                ))}
              </select>
              <select
                className={inputClass}
                value={m.kind}
                onChange={(e) => setMoments(moments.map((x, j) => (j === k ? { ...x, kind: e.target.value } : x)))}
              >
                {Object.entries(momentKinds).map(([key, v]) => (
                  <option key={key} value={key}>
                    {v.label}
                  </option>
                ))}
              </select>
              <input
                className={inputClass}
                value={m.label}
                onChange={(e) => setMoments(moments.map((x, j) => (j === k ? { ...x, label: e.target.value } : x)))}
              />
              <Button variant="ghost" onClick={() => setMoments(moments.filter((_, j) => j !== k))}>
                Remove
              </Button>
            </div>
          ))}
          <Button
            variant="ghost"
            onClick={() => setMoments([...moments, { part: 1, kind: 'reveal', label: 'New moment' }])}
          >
            Add a moment
          </Button>
          <p className="text-xs text-slate-500">
            Moments are markers for you and the editor; they don't change the story. A new draft or revision from Opus updates them.
          </p>
        </div>
      )}
    </div>
  )
}
