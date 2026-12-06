import { useEffect, useState } from 'react'
import { api, projects, type Status } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, usd } from '../ui'
import ArcEditor from './ArcEditor'

const TEST_PANELS = 5
// Rough per-panel cost: FLUX 1K image (fast $0.0075, quality $0.015) plus a share of the GLM story call.
const PER_PANEL = 0.012
const STORY_BASE = 0.01

const statusLabel: Record<string, string> = {
  queued: 'Queued',
  story: 'Writing the story',
  images: 'Drawing panels',
  voice: 'Recording narration',
  video: 'Building the video',
  done: 'Done',
  failed: 'Failed',
}

export default function EpisodeStep(props: StepProps) {
  const { project, run } = props
  const id = project.id
  const [status, setStatus] = useState<Status | null>(null)
  const [busy, setBusy] = useState(false)
  const [audioOnly, setAudioOnly] = useState(project.episode?.audioOnly ?? false)
  const [newStory, setNewStory] = useState(false)
  const ep = project.episode

  useEffect(() => {
    api.status().then(setStatus).catch(() => setStatus(null))
  }, [])

  const style = project.chosenStyle != null ? project.styles[project.chosenStyle] : null
  const drawn = project.characters.filter((c) => c.portraitFile).length
  const accepted = project.characters.filter((c) => c.portraitApproved).length
  const checks = [
    { ok: project.premise.trim().length > 0, text: 'Premise written', href: 'story' },
    { ok: !!project.arc, text: project.arc ? `Story arc planned (${project.arc.parts.length} parts)` : 'Story arc planned (otherwise written in one go)', href: 'episode', optional: true },
    { ok: !!style, text: style ? `Art style: ${style.name}` : 'Art style chosen', href: 'style', optional: audioOnly },
    {
      ok: project.characters.length > 0 && accepted === project.characters.length,
      text: `${accepted} of ${project.characters.length} portraits accepted${drawn > accepted ? ` (${drawn - accepted} drawn, not accepted)` : ''}`,
      href: 'characters',
      optional: true,
      hidden: audioOnly,
    },
    {
      ok: !!status?.settings.voice,
      text: status?.settings.voice ? 'Narrator voice chosen' : 'Narrator voice chosen (otherwise the first voice is used)',
      href: 'voice',
      optional: true,
    },
  ]
  const ready = checks.every((c) => c.ok || c.optional)
  const perPanel = audioOnly ? 0.0003 : PER_PANEL
  const cost = (n: number) => usd(STORY_BASE + n * perPanel)
  const full = project.fullPanelCount
  const freeVoice = status?.settings.voiceModel.endsWith(':free') ?? false

  async function start(mode: 'test' | 'full') {
    if (mode === 'full') {
      const msg =
        `Make the full ${audioOnly ? 'narration (voice only)' : 'episode'}: ${full} ${audioOnly ? 'lines' : 'panels'}, about ${cost(full)}.` +
        (freeVoice && full > 50 ? `\n\nThe free voice model allows about 50 recordings a day, so ${full} lines may stop part way.` : '')
      if (!confirm(msg)) return
    }
    setBusy(true)
    await run(() => projects.startEpisode(id, mode, audioOnly, newStory && ep?.mode === mode))
    setNewStory(false)
    setBusy(false)
  }

  const stamp = ep ? encodeURIComponent(ep.startedAt) : ''

  return (
    <div>
      <ArcEditor {...props} />
      <div className="grid gap-4 md:grid-cols-2">
        <section className="rounded-xl border border-slate-200 bg-white p-4">
          <h3 className="mb-3 font-semibold">Ready to make an episode?</h3>
          <ul className="space-y-1 text-sm">
            {checks.filter((c) => !c.hidden).map((c) => (
              <li key={c.text} className="flex gap-2">
                <span className={c.ok ? 'text-green-600' : c.optional ? 'text-amber-600' : 'text-red-600'}>
                  {c.ok ? '✓' : c.optional ? '!' : '✗'}
                </span>
                <a href={`#/p/${id}/${c.href}`} className="hover:underline">
                  {c.text}
                </a>
              </li>
            ))}
          </ul>
          <p className="mt-3 text-xs text-slate-500">
            Characters without an accepted portrait still appear, but may look different from panel to panel.
          </p>
        </section>

        <section className="rounded-xl border border-slate-200 bg-white p-4">
          <h3 className="mb-3 font-semibold">Make it</h3>
          <div className="mb-4 inline-flex rounded-lg bg-slate-100 p-1 text-sm">
            {[
              { v: false, label: 'Video (pictures + voice)' },
              { v: true, label: 'Voice only (just listen)' },
            ].map((o) => (
              <button
                key={o.label}
                type="button"
                onClick={() => setAudioOnly(o.v)}
                className={`rounded-md px-3 py-1.5 ${audioOnly === o.v ? 'bg-white font-medium text-indigo-700 shadow-sm' : 'text-slate-600'}`}
              >
                {o.label}
              </button>
            ))}
          </div>
          {audioOnly && (
            <p className="mb-3 text-xs text-slate-500">
              Writes the story and records the narration as one MP3, with no pictures. Costs only the story writing, so
              it's a cheap way to hear whether the story and voice work before paying for panels.
            </p>
          )}
          <div className="space-y-3 text-sm">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span>
                <b>Test run</b>: {TEST_PANELS} {audioOnly ? 'lines' : 'panels'}, about {cost(TEST_PANELS)}
              </span>
              <Button variant="primary" busy={busy} disabled={!ready || busy || !!ep?.isRunning} onClick={() => start('test')}>
                {audioOnly ? 'Make test narration' : 'Make test episode'}
              </Button>
            </div>
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span>
                <b>Full episode</b>: {full} {audioOnly ? 'lines' : 'panels'} ({project.targetMinutes} min), about {cost(full)}
              </span>
              <Button disabled={!ready || busy || !!ep?.isRunning} onClick={() => start('full')}>
                {audioOnly ? 'Make full narration' : 'Make full episode'}
              </Button>
            </div>
            {ep && ep.panels.length > 0 && !ep.isRunning && (
              <div className="rounded-lg bg-slate-50 p-3 text-xs text-slate-600">
                <p>
                  Your {ep.mode === 'test' ? 'test' : 'full'} story ({ep.panels.length} panels) is kept. Making the{' '}
                  {ep.mode === 'test' ? 'test' : 'full'} episode again, as video or voice only, reuses its script and any
                  narration and panels already made, so you only pay for what's missing.
                </p>
                <label className="mt-2 flex items-center gap-2">
                  <input type="checkbox" checked={newStory} onChange={(e) => setNewStory(e.target.checked)} />
                  Write a new {ep.mode === 'test' ? 'test' : 'full'} story instead
                </label>
              </div>
            )}
            {freeVoice && (
              <p className="text-xs text-amber-700">
                The free voice model allows about 50 recordings a day (1,000 once you have bought $10 of OpenRouter
                credit). Each panel is one recording.
              </p>
            )}
          </div>
        </section>
      </div>

      {ep && (
        <section className="mt-6">
          <div className="mb-3 flex flex-wrap items-baseline justify-between gap-2">
            <h3 className="text-lg font-semibold">
              {ep.title ?? (ep.mode === 'test' ? 'Test episode' : 'Full episode')}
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

          {ep.audioFile && (
            <div className="mb-6 rounded-xl border border-slate-200 bg-white p-4">
              <audio controls className="w-full" src={`${projects.file(id, ep.audioFile)}?v=${stamp}`} />
              <p className="mt-2 text-sm">
                <a className="text-indigo-700 hover:underline" href={projects.file(id, ep.audioFile)} download>
                  Download MP3
                </a>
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
              {ep.videoSeconds != null && ` · ${Math.floor(ep.videoSeconds / 60)}:${String(Math.round(ep.videoSeconds % 60)).padStart(2, '0')}`}
            </p>
          )}

          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {ep.panels.map((p, i) => (
              <article key={i} className="overflow-hidden rounded-xl border border-slate-200 bg-white">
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
                  <p>{p.narration}</p>
                </div>
              </article>
            ))}
          </div>
        </section>
      )}
    </div>
  )
}

function progressWidth(status: string) {
  const order = ['queued', 'story', 'images', 'voice', 'video']
  const i = Math.max(0, order.indexOf(status))
  return `${((i + 1) / (order.length + 1)) * 100}%`
}
