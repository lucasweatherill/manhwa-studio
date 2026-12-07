import { useEffect, useState } from 'react'
import { projects } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, inputClass } from '../ui'

const presets = [
  {
    name: 'Toy brick (Lego style)',
    prompt:
      'toy plastic building-brick world, characters as brick minifigures with cylindrical heads, C-shaped hands and painted faces, studded bricks and plates for every surface, glossy ABS plastic with soft reflections, tilt-shift miniature photography look, bright saturated colours, playful family-friendly animated movie feel, no logos',
  },
  { name: 'Korean webtoon', prompt: 'full-colour Korean webtoon art, clean thin line art, soft cel shading with gradients, glowing highlights, cinematic lighting, beautiful detailed faces' },
  { name: 'Black and white manga', prompt: 'classic black and white Japanese manga, crisp ink lines, screentone shading, dramatic speed lines, high contrast' },
  { name: 'Anime cel', prompt: 'TV anime cel-shaded style, bold clean outlines, flat colours with hard shadows, vibrant palette, expressive eyes' },
  { name: '3D animated film', prompt: 'stylised 3D animated feature film look, soft subsurface skin, expressive proportions, warm cinematic lighting, detailed textures' },
  { name: 'Western comic book', prompt: 'American comic book art, heavy black inks, bold halftone colour, dynamic foreshortening, gritty heroic mood' },
  { name: 'Watercolour storybook', prompt: 'soft watercolour storybook illustration, loose ink outlines, paper texture, gentle pastel washes' },
  {
    name: 'Pop art',
    prompt:
      '1960s pop art comic style, bold thick black outlines, Ben-Day halftone dots, flat primary colours (red, yellow, blue) with hot pink accents, high-contrast graphic shading, dramatic close-ups, screen-print look, no text or speech bubbles',
  },
  { name: 'Pixel art', prompt: '16-bit pixel art, limited palette, crisp pixels, retro video game scene' },
  { name: 'Chibi', prompt: 'cute chibi style, big heads and small bodies, rounded shapes, bright pastel colours, comedic expressions' },
]

export default function StyleStep({ project, run }: StepProps) {
  const [busy, setBusy] = useState<string | null>(null)
  const [drafts, setDrafts] = useState<Record<number, string>>({})
  const [custom, setCustom] = useState({ name: '', prompt: '' })
  const [world, setWorld] = useState<{ world: string | null; hasPresets: boolean } | null>(null)
  const id = project.id

  useEffect(() => {
    projects.styleWorld(id).then(setWorld).catch(() => setWorld(null))
  }, [id, project.genre])

  async function act(key: string, action: Parameters<StepProps['run']>[0]) {
    setBusy(key)
    const ok = await run(action)
    setBusy(null)
    return ok
  }

  async function drawMissing() {
    for (let i = 0; i < project.styles.length; i++) {
      if (project.styles[i].sampleFile) continue
      const ok = await act(`draw-${i}`, () => projects.drawStyle(id, i))
      if (!ok) break
    }
  }

  if (!project.premise.trim()) {
    return <p className="text-slate-600">Write the premise on the Story step first; the styles are based on it.</p>
  }

  const missing = project.styles.filter((s) => !s.sampleFile).length

  return (
    <div>
      {world?.world && world.hasPresets && (
        <div className="mb-4 flex flex-wrap items-center gap-3 rounded-xl border border-indigo-200 bg-indigo-50 p-3 text-sm" data-help="style-world">
          <p className="flex-1">
            <b>{world.world}</b> fan fiction: the 4 ready-made styles below suit this world, and the first (closest to the source's
            look) is picked by default. Draw samples to compare, or ask Opus for 4 more tailored to your premise.
          </p>
          <Button
            variant="secondary"
            busy={busy === 'presets'}
            disabled={busy !== null}
            onClick={() => {
              if (project.styles.some((s) => s.sampleFile) && !confirm(`Replace the current styles with the ${world.world} styles?`)) return
              act('presets', () => projects.stylePresets(id))
            }}
          >
            Use the {world.world} styles (free)
          </Button>
        </div>
      )}
      <div className="mb-4 flex flex-wrap items-center gap-3" data-help="style-suggest">
        <Button
          variant={project.styles.length ? 'secondary' : 'primary'}
          busy={busy === 'suggest'}
          disabled={busy !== null}
          onClick={() => {
            if (project.styles.length && !confirm('Replace the current styles with 4 new suggestions?')) return
            act('suggest', () => projects.suggestStyles(id))
          }}
        >
          {project.styles.length ? 'Suggest 4 new styles' : 'Suggest 4 styles from my theme'}
        </Button>
        {missing > 0 && (
          <Button variant="primary" disabled={busy !== null} onClick={drawMissing}>
            Draw {missing} sample{missing > 1 ? 's' : ''} (~${(missing * 0.0075).toFixed(3)})
          </Button>
        )}
        <span className="text-sm text-slate-500">
          Each sample draws the same scene, so they differ only in style. Pick 3 or 4 to draw.
        </span>
      </div>

      {project.keyScene && (
        <p className="mb-4 text-sm italic text-slate-500">Sample scene: {project.keyScene}</p>
      )}

      <div className="grid gap-4 md:grid-cols-2" data-help="style-cards">
        {project.styles.map((s, i) => {
          const chosen = project.chosenStyle === i
          const draft = drafts[i]
          return (
            <article
              key={i}
              className={`overflow-hidden rounded-xl border bg-white ${chosen ? 'border-indigo-600 ring-2 ring-indigo-200' : 'border-slate-200'}`}
            >
              <div className="flex aspect-video items-center justify-center bg-slate-100">
                {s.sampleFile ? (
                  <img src={projects.file(id, s.sampleFile)} alt={s.name} className="h-full w-full object-cover" />
                ) : (
                  <Button busy={busy === `draw-${i}`} disabled={busy !== null} onClick={() => act(`draw-${i}`, () => projects.drawStyle(id, i))}>
                    Draw sample ($0.0075)
                  </Button>
                )}
              </div>
              <div className="space-y-2 p-4">
                <div className="flex items-baseline justify-between gap-2">
                  <h3 className="font-semibold">{s.name}</h3>
                  {chosen ? (
                    <span className="text-sm font-semibold text-indigo-700">Chosen style</span>
                  ) : (
                    <Button variant="ghost" disabled={busy !== null} onClick={() => act(`choose-${i}`, () => projects.chooseStyle(id, i))}>
                      Choose this style
                    </Button>
                  )}
                </div>
                <p className="text-sm text-slate-600">{s.pitch}</p>
                <textarea
                  className={`${inputClass} h-24 text-xs`}
                  value={draft ?? s.prompt}
                  onChange={(e) => setDrafts({ ...drafts, [i]: e.target.value })}
                />
                <div className="flex gap-2">
                  {draft !== undefined && draft !== s.prompt && (
                    <Button
                      disabled={busy !== null}
                      onClick={async () => {
                        if (await act(`save-${i}`, () => projects.editStyle(id, i, s.name, draft))) {
                          const rest = { ...drafts }
                          delete rest[i]
                          setDrafts(rest)
                        }
                      }}
                    >
                      Save prompt
                    </Button>
                  )}
                  {s.sampleFile && (
                    <Button busy={busy === `draw-${i}`} disabled={busy !== null} onClick={() => act(`draw-${i}`, () => projects.drawStyle(id, i))}>
                      Redraw ($0.0075)
                    </Button>
                  )}
                </div>
              </div>
            </article>
          )
        })}
      </div>

      <div className="mt-6 rounded-xl border border-dashed border-slate-300 bg-white p-4" data-help="style-own">
        <h3 className="mb-1 text-sm font-semibold">Add a preset style</h3>
        <p className="mb-2 text-xs text-slate-500">Adds it to the list above; then draw its sample like the others.</p>
        <div className="flex flex-wrap gap-2">
          {presets.map((p) => (
            <button
              key={p.name}
              type="button"
              disabled={busy !== null || project.styles.some((s) => s.name === p.name)}
              onClick={() => act('preset', () => projects.addStyle(id, p.name, p.prompt))}
              className="rounded-full border border-slate-300 bg-white px-3 py-1 text-xs text-slate-700 hover:border-indigo-400 disabled:opacity-40"
            >
              + {p.name}
            </button>
          ))}
        </div>
      </div>

      {project.styles.length > 0 && (
        <form
          className="mt-6 space-y-2 rounded-xl border border-dashed border-slate-300 bg-white p-4"
          onSubmit={async (e) => {
            e.preventDefault()
            if (await act('custom', () => projects.addStyle(id, custom.name, custom.prompt))) setCustom({ name: '', prompt: '' })
          }}
        >
          <h3 className="text-sm font-semibold">Or describe your own style</h3>
          <input className={inputClass} placeholder="Name" value={custom.name} onChange={(e) => setCustom({ ...custom, name: e.target.value })} />
          <textarea
            className={`${inputClass} h-20`}
            placeholder="Line work, colours, lighting, rendering, mood..."
            value={custom.prompt}
            onChange={(e) => setCustom({ ...custom, prompt: e.target.value })}
          />
          <Button busy={busy === 'custom'} disabled={!custom.prompt.trim() || busy !== null}>
            Add style
          </Button>
        </form>
      )}

      {project.chosenStyle !== null && (
        <div className="mt-6">
          <Button variant="primary" onClick={() => (window.location.hash = `#/p/${id}/characters`)}>
            Next: characters
          </Button>
        </div>
      )}
    </div>
  )
}
