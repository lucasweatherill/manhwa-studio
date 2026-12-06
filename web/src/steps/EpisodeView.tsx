import { useState } from 'react'
import { projects, type Episode, type EpisodePanel, type Project, type StoryArc } from '../api'
import { approx, PER_PANEL } from '../costs'
import { Button, inputClass, usd } from '../ui'

export const statusLabel: Record<string, string> = {
  queued: 'Queued',
  story: 'Writing the story',
  images: 'Drawing panels',
  voice: 'Recording narration',
  video: 'Building the video',
  done: 'Done',
  failed: 'Failed',
}

/** Progress, the finished video or MP3, and every panel of one episode. */
export default function EpisodeView({
  id,
  ep,
  heading,
  arc,
  run,
}: {
  id: string
  ep: Episode
  heading?: string
  arc?: StoryArc | null
  run?: (action: () => Promise<Project>) => Promise<boolean>
}) {
  const stamp = encodeURIComponent(ep.startedAt)
  return (
    <section className="mt-6">
        <div className="mb-3 flex flex-wrap items-baseline justify-between gap-2">
          <h3 className="text-lg font-semibold">
            {heading ?? ep.title ?? (ep.mode === 'test' ? 'Test episode' : ep.mode === 'part' ? `Part ${ep.part}` : 'Full episode')}
            {ep.audioOnly && <span className="ml-2 text-sm font-normal text-slate-500">(voice only)</span>}
          </h3>
          <span className="text-sm text-slate-500">
            {statusLabel[ep.status] ?? ep.status}
            {ep.isRunning && ` · ${ep.progress}`} · {ep.panelCount} panels · cost so far {usd(ep.costUsd)}
          </span>
        </div>

        {ep.isRunning && (
          <div className="mb-4 h-2 overflow-hidden rounded bg-slate-200">
            <div className="h-full animate-pulse bg-indigo-500" style={{ width: progressWidth(ep.status) }} />
          </div>
        )}
        {ep.status === 'failed' && ep.error && (
          <p className="mb-4 rounded-lg bg-red-50 p-3 text-sm text-red-800">{ep.error}</p>
        )}

        {!ep.isRunning && ep.edited && run && (
          <div className="mb-6 flex flex-wrap items-center gap-3 rounded-xl border border-indigo-200 bg-indigo-50 p-4">
            <p className="flex-1 text-sm">
              <b>You've changed some panels.</b> Rebuild the {ep.audioOnly ? 'MP3' : 'video'} to include them. Nothing is redrawn or
              rewritten; only narration you edited and haven't re-recorded yet is recorded.
            </p>
            <Button
              variant="primary"
              onClick={() =>
                run(() => projects.startEpisode(id, ep.mode === 'full' ? 'full' : 'test', ep.audioOnly, false, ep.mode === 'part' ? ep.part : 0))
              }
            >
              Rebuild the {ep.audioOnly ? 'MP3' : 'video'}
            </Button>
          </div>
        )}

        {!ep.isRunning && arc && <BeatCheck id={id} ep={ep} arc={arc} run={run} />}

        {ep.audioFile && (
          <div className="mb-6 rounded-xl border border-slate-200 bg-white p-4">
            <audio controls className="w-full" src={`${projects.file(id, ep.audioFile)}?v=${stamp}`} />
            <p className="mt-2 text-sm">
              <a className="text-indigo-700 hover:underline" href={projects.file(id, ep.audioFile)} download>
                Download MP3
              </a>
              {ep.status === 'done' && (
                <>
                  {' · '}
                  <a className="text-indigo-700 hover:underline" href={projects.captions(id, ep.mode === 'part' ? ep.part : 0)} download>
                    Captions (SRT)
                  </a>
                </>
              )}
              {ep.videoSeconds != null && ` · ${Math.floor(ep.videoSeconds / 60)}:${String(Math.round(ep.videoSeconds % 60)).padStart(2, '0')}`}
            </p>
          </div>
        )}
        {ep.videoFile && (
          <video
            controls
            className="mb-6 max-h-[70vh] w-full rounded-xl bg-black"
            src={`${projects.file(id, ep.videoFile)}?v=${stamp}`}
          />
        )}
        {ep.videoFile && (
          <p className="-mt-4 mb-6 text-sm">
            <a className="text-indigo-700 hover:underline" href={projects.file(id, ep.videoFile)} download>
              Download video
            </a>
            {ep.status === 'done' && (
              <>
                {' · '}
                <a className="text-indigo-700 hover:underline" href={projects.captions(id, ep.mode === 'part' ? ep.part : 0)} download>
                  Captions (SRT)
                </a>
                {ep.captionsBurned && <span className="text-slate-500"> · captions burned in</span>}
              </>
            )}
            {ep.videoSeconds != null && ` · ${Math.floor(ep.videoSeconds / 60)}:${String(Math.round(ep.videoSeconds % 60)).padStart(2, '0')}`}
          </p>
        )}

        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {ep.panels.map((p, i) => (
            <PanelCard key={i} id={id} ep={ep} panel={p} index={i} stamp={stamp} run={run} />
          ))}
        </div>
      </section>
  )
}

function progressWidth(status: string) {
  const order = ['queued', 'story', 'images', 'voice', 'video']
  const i = Math.max(0, order.indexOf(status))
  return `${((i + 1) / (order.length + 1)) * 100}%`
}

/** Shows which of the plan's beats the writer put on the page, using the beat number each panel was tagged with. */
function BeatCheck({
  id,
  ep,
  arc,
  run,
}: {
  id: string
  ep: Episode
  arc: StoryArc
  run?: (action: () => Promise<Project>) => Promise<boolean>
}) {
  const [busy, setBusy] = useState<string | null>(null)
  const slot = ep.mode === 'part' ? ep.part : 0
  const fillCost = (n: number) => {
    const part = arc.parts[n - 1]
    const beats = Math.max(1, part.beats.split('\n').filter((b) => b.trim()).length)
    const count = Math.min(4, Math.max(2, Math.round(part.panels / beats)))
    return 0.005 + count * (ep.audioOnly ? 0.0003 : PER_PANEL)
  }
  const partsInEpisode = [...new Set(ep.panels.map((p) => p.part).filter((n): n is number => !!n))].sort((a, b) => a - b)
  const rows = partsInEpisode
    .map((n) => {
      const part = arc.parts[n - 1]
      if (!part) return null
      const beats = part.beats.split('\n').map((b) => b.trim()).filter(Boolean)
      if (beats.length === 0) return null
      const panelsFor = (k: number) =>
        ep.panels.map((p, i) => ({ p, i })).filter(({ p }) => p.part === n && p.beat && parseInt(p.beat, 10) === k).map(({ i }) => i + 1)
      return { n, title: part.title, beats: beats.map((b, k) => ({ text: b, panels: panelsFor(k + 1) })) }
    })
    .filter((r): r is NonNullable<typeof r> => r !== null)
  if (rows.length === 0) return null
  const total = rows.reduce((t, r) => t + r.beats.length, 0)
  const shown = rows.reduce((t, r) => t + r.beats.filter((b) => b.panels.length > 0).length, 0)
  const ok = shown === total
  return (
    <details className={`mb-6 rounded-xl border p-4 ${ok ? 'border-green-200 bg-green-50' : 'border-amber-200 bg-amber-50'}`} open={!ok}>
      <summary className="cursor-pointer text-sm font-semibold">
        Beat check: {shown} of {total} planned beats are on the page {ok ? '✓' : ''}
      </summary>
      {!ok && ep.mode === 'test' && (
        <p className="mt-1 text-xs text-slate-600">A test run only covers the opening panels, so later beats are expected to be missing.</p>
      )}
      <div className="mt-2 space-y-3">
        {rows.map((r) => (
          <div key={r.n}>
            <p className="text-sm font-medium">
              Part {r.n}: {r.title}
            </p>
            <ul className="mt-1 space-y-0.5 text-sm">
              {r.beats.map((b, k) => (
                <li key={k} className={b.panels.length ? 'text-slate-700' : 'text-amber-800'}>
                  {b.panels.length ? '✓' : '✗'} {k + 1}. {b.text}{' '}
                  <span className="text-xs text-slate-500">
                    {b.panels.length ? `(panel${b.panels.length > 1 ? 's' : ''} ${b.panels.join(', ')})` : '(not shown)'}
                  </span>
                  {!b.panels.length && run && !(ep.mode === 'test' && r.n > 1) && (
                    <button
                      className="ml-2 rounded border border-amber-300 bg-white px-2 py-0.5 text-xs font-medium text-amber-900 hover:bg-amber-100 disabled:opacity-50"
                      disabled={busy !== null}
                      title="Writes, draws and voices a few panels for this beat and slots them in where it belongs"
                      onClick={async () => {
                        setBusy(`${r.n}-${k}`)
                        await run(() => projects.fillBeat(id, slot, r.n, k + 1))
                        setBusy(null)
                      }}
                    >
                      {busy === `${r.n}-${k}` ? 'Writing and drawing...' : `Fill this beat (~${approx(fillCost(r.n))})`}
                    </button>
                  )}
                </li>
              ))}
            </ul>
          </div>
        ))}
      </div>
      <p className="mt-2 text-xs text-slate-500">
        Uses the beat number the writer tagged on each panel, checked against the plan as it is now. If you've changed the
        plan since, write the story again to match.
      </p>
    </details>
  )
}

/** One panel, with fixes: edit its narration or picture description, draw it again, or record its line again. */
function PanelCard(props: {
  id: string
  ep: Episode
  panel: EpisodePanel
  index: number
  stamp: string
  run?: (action: () => Promise<Project>) => Promise<boolean>
}) {
  const { id, ep, panel: p, index: i, stamp, run } = props
  const part = ep.mode === 'part' ? ep.part : 0
  const [editing, setEditing] = useState(false)
  const [narration, setNarration] = useState(p.narration)
  const [imagePrompt, setImagePrompt] = useState(p.imagePrompt)
  const [busy, setBusy] = useState<string | null>(null)
  const canFix = !!run && !ep.isRunning

  async function act(key: string, action: () => Promise<Project>) {
    if (!run) return
    setBusy(key)
    await run(action)
    setBusy(null)
  }
  const textChanged = narration.trim() !== p.narration
  const promptChanged = imagePrompt.trim() !== p.imagePrompt

  return (
    <article className="overflow-hidden rounded-xl border border-slate-200 bg-white">
      {!ep.audioOnly && (
        <div className="flex aspect-video items-center justify-center bg-slate-100">
          {p.imageFile ? (
            <img src={`${projects.file(id, p.imageFile)}?v=${stamp}`} alt={`Panel ${i + 1}`} className="h-full w-full object-cover" />
          ) : (
            <span className="text-xs text-slate-400">Panel {i + 1}</span>
          )}
        </div>
      )}
      <div className="space-y-2 p-3 text-sm">
        <div className="flex items-center justify-between text-xs text-slate-500">
          <span>
            {i + 1}. {p.shot}
            {p.characters.length > 0 && ` · ${p.characters.join(', ')}`}
          </span>
          {p.audioFile && <audio controls preload="none" className="h-7 w-32" src={`${projects.file(id, p.audioFile)}?v=${stamp}`} />}
        </div>
        {p.beat && (
          <p className="text-xs font-medium text-indigo-700">
            Part {p.part} · Beat {p.beat}
          </p>
        )}
        {!editing && <p>{p.narration}</p>}
        {!editing && !p.audioFile && ep.status === 'done' && (
          <p className="text-xs text-amber-700">Narration changed: recorded when you rebuild, or re-record it now.</p>
        )}
        {canFix && !editing && (
          <button className="text-xs font-medium text-indigo-700 hover:underline" onClick={() => setEditing(true)}>
            Fix this panel
          </button>
        )}
        {canFix && editing && (
          <div className="space-y-2 border-t border-slate-100 pt-2">
            <label className="block text-xs font-medium text-slate-600">
              Narration
              <textarea className={`${inputClass} mt-1 h-20`} value={narration} onChange={(e) => setNarration(e.target.value)} />
            </label>
            {!ep.audioOnly && (
              <label className="block text-xs font-medium text-slate-600">
                What the picture shows
                <textarea className={`${inputClass} mt-1 h-20`} value={imagePrompt} onChange={(e) => setImagePrompt(e.target.value)} />
              </label>
            )}
            <div className="flex flex-wrap gap-2">
              <Button
                variant="primary"
                busy={busy === 'save'}
                disabled={busy !== null || (!textChanged && !promptChanged)}
                onClick={() =>
                  act('save', () => projects.editPanel(id, part, i, { narration, imagePrompt })).then(() => setEditing(false))
                }
              >
                Save text
              </Button>
              {!ep.audioOnly && (
                <Button
                  variant="secondary"
                  busy={busy === 'redraw'}
                  disabled={busy !== null}
                  title="Draws this panel again from the description above (a new attempt even if you didn't change it)"
                  onClick={() =>
                    act('redraw', async () => {
                      if (textChanged) await projects.editPanel(id, part, i, { narration })
                      return projects.redrawPanel(id, part, i, imagePrompt)
                    })
                  }
                >
                  Redraw picture (~{approx(PER_PANEL)})
                </Button>
              )}
              <Button
                variant="secondary"
                busy={busy === 'voice'}
                disabled={busy !== null}
                title="Records this line again, in the voice chosen now"
                onClick={() =>
                  act('voice', async () => {
                    if (textChanged || promptChanged) await projects.editPanel(id, part, i, { narration, imagePrompt })
                    return projects.revoicePanel(id, part, i)
                  })
                }
              >
                Re-record line
              </Button>
              <Button
                variant="ghost"
                disabled={busy !== null}
                onClick={() => {
                  setNarration(p.narration)
                  setImagePrompt(p.imagePrompt)
                  setEditing(false)
                }}
              >
                Close
              </Button>
            </div>
            <p className="text-xs text-slate-500">
              Changes show in the {ep.audioOnly ? 'MP3' : 'video'} after you rebuild it (the button appears at the top).
            </p>
          </div>
        )}
      </div>
    </article>
  )
}
