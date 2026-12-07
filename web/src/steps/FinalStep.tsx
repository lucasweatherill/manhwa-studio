import { useState } from 'react'
import { projects, type FinalCut } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, Field, SaveBadge, inputClass, useAutosave, usd } from '../ui'
import { approx, PLAN_COST } from '../costs'
import { statusLabel } from './EpisodeView'

const clock = (s: number) => {
  const t = Math.floor(s)
  const h = Math.floor(t / 3600)
  const m = Math.floor((t % 3600) / 60)
  const sec = String(t % 60).padStart(2, '0')
  return h > 0 ? `${h}:${String(m).padStart(2, '0')}:${sec}` : `${m}:${sec}`
}

type Kit = Pick<FinalCut, 'youTubeTitle' | 'description' | 'tags' | 'thumbnailIdea' | 'thumbnailText'>
const kitOf = (f: FinalCut | null): Kit => ({
  youTubeTitle: f?.youTubeTitle ?? '',
  description: f?.description ?? '',
  tags: f?.tags ?? '',
  thumbnailIdea: f?.thumbnailIdea ?? '',
  thumbnailText: f?.thumbnailText ?? '',
})

function Copy({ text }: { text: string }) {
  const [done, setDone] = useState(false)
  return (
    <button
      className="text-xs font-medium text-indigo-700 hover:underline"
      onClick={() => navigator.clipboard.writeText(text).then(() => {
        setDone(true)
        setTimeout(() => setDone(false), 1500)
      })}
    >
      {done ? 'Copied' : 'Copy'}
    </button>
  )
}

/** Joins the finished parts into one upload and prepares the YouTube title, description, chapters and thumbnail. */
export default function FinalStep({ project, setProject, run }: StepProps) {
  const id = project.id
  const arc = project.arc
  const f = project.final
  const [audioOnly, setAudioOnly] = useState(f?.audioOnly ?? false)
  const [busy, setBusy] = useState<string | null>(null)
  const [kit, setKit] = useState<Kit>(kitOf(f))
  const saveState = useAutosave(
    kit,
    (k) =>
      projects
        .saveKit(id, { title: k.youTubeTitle, description: k.description, tags: k.tags, thumbnailIdea: k.thumbnailIdea, thumbnailText: k.thumbnailText })
        .then(setProject),
    true,
  )

  async function act(key: string, action: Parameters<typeof run>[0], takeKit = false) {
    setBusy(key)
    await run(async () => {
      const p = await action()
      if (takeKit) setKit(kitOf(p.final))
      return p
    })
    setBusy(null)
  }

  if (!arc || arc.parts.length === 0) {
    return (
      <section className="rounded-xl border border-slate-200 bg-white p-6">
        <h3 className="font-semibold">Final video</h3>
        <p className="text-sm text-slate-600">
          Plan the story on the <a className="text-indigo-700 hover:underline" href={`#/p/${id}/plan`}>Plan tab</a> and make its
          parts first. This page joins the finished parts into one upload with chapters.
        </p>
      </section>
    )
  }

  const rows = arc.parts.map((part, i) => {
    const ep = project.partEpisodes[String(i + 1)]
    const hasFile = !!ep && ep.status === 'done' && (audioOnly ? !!(ep.audioFile ?? ep.videoFile) : !!ep.videoFile)
    return { n: i + 1, part, ep, ready: hasFile }
  })
  const ready = rows.filter((r) => r.ready).length
  const missing = rows.filter((r) => !r.ready)
  const output = f ? (f.audioOnly ? f.audioFile : f.videoFile) : null
  const chapters = f?.chapters ?? []
  const chapterText = chapters.map((c) => `${clock(c.seconds)} ${c.title}`).join('\n')
  const shortChapters = chapters.some((c, k) => (k + 1 < chapters.length ? chapters[k + 1].seconds : (f?.seconds ?? 0)) - c.seconds < 10)
  const fullDescription = [kit.description.trim(), chapterText && `Chapters\n${chapterText}`].filter(Boolean).join('\n\n')
  const stale =
    f?.status === 'done' &&
    f.finishedAt !== null &&
    rows.some((r) => r.ep?.finishedAt && new Date(r.ep.finishedAt) > new Date(f.finishedAt!))

  return (
    <div className="space-y-6">
      {/* 1. Join the parts */}
      <section className="rounded-xl border border-slate-200 bg-white p-4" data-help="final-join">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="max-w-2xl">
            <h3 className="font-semibold">1. Join the parts</h3>
            <p className="text-sm text-slate-600">
              Every finished part is joined, in order, into one upload. Each part becomes a YouTube chapter. Joining is free: nothing
              is redrawn or recorded.
            </p>
          </div>
          <div className="flex rounded-lg border border-slate-200 text-sm">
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
        </div>

        <ul className="mt-3 divide-y divide-slate-100 text-sm">
          {rows.map((r) => (
            <li key={r.n} className="flex flex-wrap items-center gap-3 py-1.5">
              <span className={`w-5 ${r.ready ? 'text-green-700' : 'text-amber-700'}`}>{r.ready ? '✓' : '○'}</span>
              <span className="flex-1">
                Part {r.n}: {r.part.title}
              </span>
              <span className="text-xs text-slate-500">
                {r.ready
                  ? r.ep?.videoSeconds != null
                    ? clock(r.ep.videoSeconds)
                    : 'Ready'
                  : r.ep?.isRunning
                    ? statusLabel[r.ep.status] ?? r.ep.status
                    : r.ep?.status === 'done' && !audioOnly
                      ? 'Made as voice only: make it as video'
                      : r.ep?.status === 'failed'
                        ? 'Failed'
                        : 'Not made yet'}
              </span>
              {r.ep && (
                <a className="text-xs text-indigo-700 hover:underline" href={`#/p/${id}/episode?part=${r.n}`}>
                  View
                </a>
              )}
            </li>
          ))}
        </ul>

        <div className="mt-3 flex flex-wrap items-center gap-3">
          <Button
            variant="primary"
            busy={busy === 'build' || (f?.isRunning ?? false)}
            disabled={busy !== null || ready === 0 || (f?.isRunning ?? false)}
            onClick={() => act('build', () => projects.buildFinal(id, audioOnly))}
          >
            {output ? 'Build it again' : audioOnly ? 'Build the final MP3' : 'Build the final video'} ({ready} of {rows.length} parts)
          </Button>
          {missing.length > 0 && ready > 0 && (
            <span className="text-sm text-amber-700">
              Parts {missing.map((r) => r.n).join(', ')} aren't finished, so they'd be left out. Make them on the{' '}
              <a className="underline" href={`#/p/${id}/plan`}>
                Plan tab
              </a>
              .
            </span>
          )}
          {ready === 0 && (
            <span className="text-sm text-slate-500">
              No parts are finished{audioOnly ? '' : ' as video'} yet. Use "Make this part" on the{' '}
              <a className="text-indigo-700 underline" href={`#/p/${id}/plan`}>
                Plan tab
              </a>
              .
            </span>
          )}
        </div>
        {f?.isRunning && <p className="mt-2 text-sm text-slate-600">{f.progress}...</p>}
        {f?.status === 'failed' && f.error && <p className="mt-2 rounded-lg bg-red-50 p-3 text-sm text-red-800">{f.error}</p>}
        {stale && (
          <p className="mt-2 text-sm text-amber-700">A part was made again after this was built. Build it again to include the change.</p>
        )}

        {output && f && !f.isRunning && (
          <div className="mt-4">
            {f.audioOnly ? (
              <audio controls className="w-full" src={`${projects.file(id, output)}?v=${encodeURIComponent(f.finishedAt ?? '')}`} />
            ) : (
              <video
                controls
                className="max-h-[70vh] w-full rounded-xl bg-black"
                src={`${projects.file(id, output)}?v=${encodeURIComponent(f.finishedAt ?? '')}`}
              />
            )}
            <p className="mt-2 text-sm">
              <a className="text-indigo-700 hover:underline" href={projects.file(id, output)} download>
                Download {f.audioOnly ? 'MP3' : 'video'}
              </a>
              {' · '}
              <a className="text-indigo-700 hover:underline" href={projects.finalCaptions(id)} download>
                Captions (SRT)
              </a>
              {f.seconds != null && ` · ${clock(f.seconds)}`} · parts {f.parts.join(', ')}
            </p>
            {!f.audioOnly && (
              <p className="mt-1 text-xs text-slate-500">
                To add the captions on YouTube: YouTube Studio, your video, Subtitles, Add language, then Upload file and pick the SRT
                ("with timing"). The video itself has captions burned in only if its parts were built with that option on (6. Episode tab).
              </p>
            )}
          </div>
        )}
      </section>

      {/* 2. YouTube details */}
      <section className="rounded-xl border border-slate-200 bg-white p-4" data-help="final-kit">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="max-w-2xl">
            <h3 className="font-semibold">2. YouTube title, description and tags</h3>
            <p className="text-sm text-slate-600">
              Opus drafts these from your story without spoiling the twists or the ending. Edit anything; it saves as you type.
            </p>
          </div>
          <div className="flex items-center gap-2">
            <SaveBadge state={saveState} />
            <Button
              variant={kit.youTubeTitle ? 'secondary' : 'primary'}
              busy={busy === 'kit'}
              disabled={busy !== null}
              onClick={() => {
                if (kit.youTubeTitle && !confirm('Replace the title, description, tags and thumbnail idea with a new draft?')) return
                act('kit', () => projects.draftKit(id), true)
              }}
            >
              {kit.youTubeTitle ? 'Draft again' : 'Draft with Opus'} (~{approx(PLAN_COST.revisePart)})
            </Button>
          </div>
        </div>

        <div className="mt-3 space-y-3">
          <Field label={`Title (${kit.youTubeTitle.length}/100, aim for under 70)`}>
            <div className="flex items-center gap-2">
              <input className={inputClass} value={kit.youTubeTitle} onChange={(e) => setKit({ ...kit, youTubeTitle: e.target.value })} />
              <Copy text={kit.youTubeTitle} />
            </div>
          </Field>
          <Field label="Description">
            <textarea className={`${inputClass} h-32`} value={kit.description} onChange={(e) => setKit({ ...kit, description: e.target.value })} />
          </Field>
          <div className="rounded-lg bg-slate-50 p-3">
            <div className="mb-1 flex items-center justify-between">
              <p className="text-sm font-medium">Chapters (added to the end of the description)</p>
              {chapterText && <Copy text={chapterText} />}
            </div>
            {chapterText ? (
              <pre className="whitespace-pre-wrap text-sm">{chapterText}</pre>
            ) : (
              <p className="text-xs text-slate-500">Build the final video first; the chapter times come from it.</p>
            )}
            {chapters.length > 0 && chapters.length < 3 && (
              <p className="mt-1 text-xs text-amber-700">YouTube only shows chapters when there are at least 3.</p>
            )}
            {shortChapters && <p className="mt-1 text-xs text-amber-700">YouTube needs every chapter to be at least 10 seconds long.</p>}
          </div>
          <div className="flex items-center justify-between rounded-lg border border-slate-200 p-3">
            <p className="text-sm">Full description with chapters, ready to paste into YouTube</p>
            <Copy text={fullDescription} />
          </div>
          <Field label="Tags (comma separated)">
            <div className="flex items-center gap-2">
              <input className={inputClass} value={kit.tags} onChange={(e) => setKit({ ...kit, tags: e.target.value })} />
              <Copy text={kit.tags} />
            </div>
          </Field>
        </div>
      </section>

      {/* 3. Thumbnail */}
      <section className="rounded-xl border border-slate-200 bg-white p-4" data-help="final-thumb">
        <h3 className="font-semibold">3. Thumbnail</h3>
        <p className="text-sm text-slate-600">
          Drawn in your art style with your main characters' portraits as references, at 2K (16:9).
        </p>
        <div className="mt-3 grid gap-4 md:grid-cols-2">
          <div className="space-y-3">
            <Field label="What it shows">
              <textarea
                className={`${inputClass} h-24`}
                placeholder="e.g. Close-up of Jin-woo's glowing eyes in the rain, the red gate behind him."
                value={kit.thumbnailIdea}
                onChange={(e) => setKit({ ...kit, thumbnailIdea: e.target.value })}
              />
            </Field>
            <Field label="Text on the thumbnail (2 to 4 words; leave empty for none)">
              <input className={inputClass} value={kit.thumbnailText} onChange={(e) => setKit({ ...kit, thumbnailText: e.target.value })} />
            </Field>
            <Button
              variant="primary"
              busy={busy === 'thumb'}
              disabled={busy !== null || (!kit.thumbnailIdea.trim() && !project.keyScene)}
              onClick={() => act('thumb', () => projects.drawThumbnail(id))}
            >
              {f?.thumbnailFile ? 'Draw again' : 'Draw the thumbnail'} (~{approx(0.06)})
            </Button>
            <p className="text-xs text-slate-500">
              The image model sometimes misspells text. If it does, draw it again, or leave the text empty and add it yourself.
            </p>
          </div>
          <div className="flex aspect-video items-center justify-center overflow-hidden rounded-lg bg-slate-100">
            {f?.thumbnailFile ? (
              <a href={projects.file(id, f.thumbnailFile)} download className="h-full w-full">
                <img src={projects.file(id, f.thumbnailFile)} alt="Thumbnail" className="h-full w-full object-cover" />
              </a>
            ) : (
              <span className="text-xs text-slate-400">No thumbnail yet</span>
            )}
          </div>
        </div>
        {f?.thumbnailFile && (
          <p className="mt-2 text-sm">
            <a className="text-indigo-700 hover:underline" href={projects.file(id, f.thumbnailFile)} download>
              Download thumbnail
            </a>{' '}
            <span className="text-xs text-slate-500">YouTube accepts images up to 2 MB; if it's bigger, save it as JPG first.</span>
          </p>
        )}
        {f && f.costUsd > 0 && <p className="mt-3 text-xs text-slate-500">Spent on this page so far: {usd(f.costUsd)}</p>}
      </section>

      {/* 4. Next season */}
      <SequelSection project={project} run={run} />
    </div>
  )
}

/** Starts the next season: a new story with this one's settings, styles and cast (in their latest look) and a recap. */
function SequelSection({ project, run }: Pick<StepProps, 'project' | 'run'>) {
  const [busy, setBusy] = useState(false)
  const next = (project.previously?.season ?? 1) + 1
  return (
    <section className="rounded-xl border border-slate-200 bg-white p-4" data-help="final-next">
      <h3 className="font-semibold">4. What's next</h3>
      <p className="text-sm text-slate-600">
        Start season {next} as a new story: same genre, settings, art style and characters, each in their look from the end of
        this story. The plan's recap and the story bible's facts carry over, so the new season picks up where this one ends.
        Episodes and the video stay here. Free: no model is called.
      </p>
      <Button
        className="mt-3"
        variant="primary"
        busy={busy}
        onClick={async () => {
          setBusy(true)
          await run(async () => {
            const sequel = await projects.startSequel(project.id)
            window.location.hash = `#/p/${sequel.id}/story`
            return sequel
          })
          setBusy(false)
        }}
      >
        Start season {next}
      </Button>
    </section>
  )
}
