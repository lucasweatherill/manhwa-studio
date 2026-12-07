import { useEffect, useState } from 'react'
import { api, projects, type Status } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, CaptionToggle } from '../ui'
import EpisodeView from './EpisodeView'
import { approx, confirmSpend, episodeCost } from '../costs'

const TEST_PANELS = 5


export default function EpisodeStep(props: StepProps) {
  const { project, run } = props
  const id = project.id
  const [status, setStatus] = useState<Status | null>(null)
  const [busy, setBusy] = useState(false)
  const [audioOnly, setAudioOnly] = useState(project.episode?.audioOnly ?? false)
  const [newStory, setNewStory] = useState(false)
  const ep = project.episode
  const episodes = [
    ...(ep ? [{ key: 'main', label: ep.mode === 'full' ? 'Full episode' : 'Test episode', ep }] : []),
    ...Object.entries(project.partEpisodes ?? {})
      .sort(([a], [b]) => Number(a) - Number(b))
      .map(([n, e]) => ({ key: `part-${n}`, label: `Part ${n}`, ep: e })),
  ]
  const [showing, setShowing] = useState<string | null>(() => {
    const m = /part=(\d+)/.exec(window.location.hash)
    return m ? `part-${m[1]}` : null
  })
  const shown = episodes.find((e) => e.key === showing) ?? episodes.find((e) => e.ep.isRunning) ?? episodes[0]

  useEffect(() => {
    api.status().then(setStatus).catch(() => setStatus(null))
  }, [])

  const style = project.chosenStyle != null ? project.styles[project.chosenStyle] : null
  const drawn = project.characters.filter((c) => c.portraitFile).length
  const accepted = project.characters.filter((c) => c.portraitApproved).length
  const checks = [
    { ok: project.premise.trim().length > 0, text: 'Premise written', href: 'story' },
    { ok: !!project.arc, text: project.arc ? `Story arc planned (${project.arc.parts.length} parts)` : 'Story arc planned (otherwise written in one go)', href: 'plan', optional: true },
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
  const cost = (n: number) => approx(episodeCost(n, audioOnly))
  const full = project.fullPanelCount
  const freeVoice = status?.settings.voiceModel.endsWith(':free') ?? false

  async function start(mode: 'test' | 'full') {
    const n = mode === 'full' ? full : TEST_PANELS
    const what =
      `Make the ${mode === 'full' ? 'full' : 'test'} ${audioOnly ? 'narration (voice only)' : 'episode'}: ${n} ${audioOnly ? 'lines' : 'panels'}` +
      (mode === 'full' && freeVoice && full > 50 ? ` (the free voice model allows about 50 recordings a day, so ${full} lines may stop part way)` : '')
    if (!(await confirmSpend(episodeCost(n, audioOnly), what, mode === 'full'))) return
    setBusy(true)
    await run(() => projects.startEpisode(id, mode, audioOnly, newStory && ep?.mode === mode))
    setNewStory(false)
    setBusy(false)
  }


  return (
    <div>
      <div className="grid gap-4 md:grid-cols-2">
        <section className="rounded-xl border border-slate-200 bg-white p-4" data-help="ep-ready">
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

        <section className="rounded-xl border border-slate-200 bg-white p-4" data-help="ep-make">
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
          {!audioOnly && (
            <div className="mb-3">
              <CaptionToggle burn={project.burnCaptions} onChange={(b) => run(() => projects.setBurnCaptions(id, b))} />
            </div>
          )}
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

      {episodes.length > 0 && (
        <div className="mt-6 flex flex-wrap items-center gap-2" data-help="ep-show">
          <span className="text-sm font-medium text-slate-600">Show:</span>
          {episodes.map((e) => (
            <button
              key={e.key}
              type="button"
              onClick={() => setShowing(e.key)}
              className={`rounded-full border px-3 py-1 text-xs ${shown?.key === e.key ? 'border-indigo-600 bg-indigo-600 text-white' : 'border-slate-300 bg-white text-slate-700'}`}
            >
              {e.label}
              {e.ep.isRunning ? ' (making...)' : ''}
            </button>
          ))}
        </div>
      )}
      {shown && <EpisodeView id={id} ep={shown.ep} arc={project.arc} run={run} heading={shown.ep.title ? `${shown.label}: ${shown.ep.title}` : shown.label} />}
    </div>
  )
}

