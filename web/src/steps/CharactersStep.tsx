import { useEffect, useRef, useState } from 'react'
import { api, projects, type Character, type Project, type Pronunciation, type VoiceList } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, Combo, Field, inputClass, SaveBadge, useAutosave } from '../ui'

const MAX = 10
const options = {
  role: ['Main character', 'Love interest', 'Rival', 'Villain', 'Mentor', 'Sidekick', 'Family member'],
  sex: ['Male', 'Female'],
  race: ['Korean', 'Japanese', 'Chinese', 'East Asian', 'Southeast Asian', 'South Asian', 'Caucasian', 'Black', 'Latino', 'Middle Eastern', 'Pacific Islander', 'Mixed', 'Elf', 'Demon', 'Android'],
  hairStyle: [
    'Bald', 'Buzz cut', 'Short and neat', 'Fade', 'Undercut', 'Slicked back', 'Side part', 'Curtain bangs', 'Spiky', 'Messy',
    'Medium length', 'Long and straight', 'Long and wavy', 'Curly', 'Afro', 'Ponytail', 'High ponytail', 'Bun', 'Braids',
    'Twin tails', 'Bob', 'Pixie cut', 'Dreadlocks',
  ],
  hair: ['Black', 'Dark brown', 'Brown', 'Blonde', 'Platinum', 'Red', 'Auburn', 'Silver', 'White', 'Blue', 'Pink', 'Purple', 'Green'],
  eyes: ['Brown', 'Dark brown', 'Black', 'Blue', 'Green', 'Grey', 'Hazel', 'Amber', 'Red', 'Gold', 'Violet'],
  body: ['Slim', 'Athletic', 'Muscular', 'Average', 'Curvy', 'Stocky', 'Heavy-set', 'Petite'],
  traits: [
    'beautiful', 'handsome', 'cute', 'buxom', 'charismatic', 'elegant', 'rugged', 'mysterious', 'intimidating',
    'cold stare', 'gentle smile', 'always smiling', 'regal bearing', 'scar over left eye', 'tattooed arms', 'freckles',
    'glasses', 'eyepatch', 'pierced ears', 'glowing eyes', 'beard', 'stubble', 'clean-shaven',
  ],
}

const newCharacter = (n: number): Character => ({
  id: Math.random().toString(16).slice(2, 10).padEnd(8, '0'),
  name: `Character ${n}`,
  role: n === 1 ? 'Main character' : 'Sidekick',
  sex: 'Male',
  age: 25,
  race: 'East Asian',
  hairColour: 'Black',
  hairStyle: 'Short and neat',
  eyeColour: 'Brown',
  heightCm: 175,
  bodyStyle: 'Athletic',
  traits: '',
  keyDetails: '',
  outfit: '',
  portraitFile: null,
  portraitApproved: false,
  outfits: [],
  poseSheetFile: null,
  outfitSheetFile: null,
  stages: [],
})

export default function CharactersStep({ project, setProject, run }: StepProps) {
  const id = project.id
  const [cast, setCast] = useState<Character[]>(project.characters)
  const [dirty, setDirty] = useState(false)
  const [busy, setBusy] = useState<string | null>(null)
  const castRef = useRef(cast)
  castRef.current = cast
  const saveState = useAutosave(
    cast,
    async (c) => {
      const p = await projects.saveCharacters(id, c)
      setProject(p)
      if (JSON.stringify(castRef.current) === JSON.stringify(c)) setDirty(false)
    },
    dirty,
  )

  // Take server changes (new portraits, suggestions) unless there are unsaved edits.
  useEffect(() => {
    if (!dirty) setCast(project.characters)
  }, [project.characters, dirty])

  function edit(i: number, patch: Partial<Character>) {
    setCast((c) => c.map((x, j) => (j === i ? { ...x, ...patch } : x)))
    setDirty(true)
  }

  async function act(key: string, action: Parameters<StepProps['run']>[0]) {
    setBusy(key)
    const ok = await run(action)
    setBusy(null)
    if (ok) setDirty(false)
    return ok
  }

  async function save() {
    return act('save', () => projects.saveCharacters(id, cast))
  }

  async function draw(c: Character) {
    setBusy(`draw-${c.id}`)
    const ok = await run(async () => {
      if (dirty) await projects.saveCharacters(id, cast)
      return projects.drawPortrait(id, c.id)
    })
    setBusy(null)
    if (ok) setDirty(false)
  }

  /** Saves unsaved edits first, then runs a server action for one character. */
  async function charAction(key: string, action: () => Promise<Project>) {
    setBusy(key)
    const ok = await run(async () => {
      if (dirty) await projects.saveCharacters(id, cast)
      return action()
    })
    setBusy(null)
    if (ok) setDirty(false)
  }

  const style = project.chosenStyle != null ? project.styles[project.chosenStyle] : null
  const approved = cast.filter((c) => c.portraitApproved).length

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3" data-help="chars-toolbar">
        <Button
          variant={cast.length ? 'secondary' : 'primary'}
          busy={busy === 'suggest'}
          disabled={busy !== null || cast.length >= MAX || !project.premise.trim()}
          onClick={async () => {
            if (dirty && !(await save())) return
            act('suggest', () => projects.suggestCast(id))
          }}
        >
          Suggest a cast from my story
        </Button>
        <Button
          disabled={busy !== null || cast.length >= MAX}
          onClick={() => {
            setCast((c) => [...c, newCharacter(c.length + 1)])
            setDirty(true)
          }}
        >
          Add character
        </Button>
        <span className="text-sm text-slate-500">
          {cast.length} of {MAX} characters, {approved} portrait{approved === 1 ? '' : 's'} accepted
        </span>
        <SaveBadge state={dirty ? saveState : 'saved'} />
      </div>

      {!style && (
        <p className="mb-4 rounded-lg bg-amber-50 p-3 text-sm text-amber-900">
          Choose an art style first. Portraits are drawn in that style so every panel matches.
        </p>
      )}
      <p className="mb-4 text-sm text-slate-500">
        Draw one full-body portrait at a time ($0.015 each). Redraw until you like it, then accept it. Accepted portraits
        are the reference for that character in every sheet and panel. Leave the outfit blank to have one designed from your
        story's theme.
      </p>

      <div className="space-y-4" data-help="chars-cards">
        {cast.map((c, i) => (
          <article key={c.id} className="grid gap-4 rounded-xl border border-slate-200 bg-white p-4 md:grid-cols-[220px_1fr]">
            <div>
              <div className="flex aspect-[3/4] items-center justify-center overflow-hidden rounded-lg bg-slate-100">
                {c.portraitFile ? (
                  <img src={projects.file(id, c.portraitFile)} alt={c.name} className="h-full w-full object-contain" />
                ) : (
                  <span className="px-4 text-center text-xs text-slate-400">No portrait yet</span>
                )}
              </div>
              <div className="mt-2 flex flex-wrap gap-2">
                <Button
                  variant={c.portraitFile ? 'secondary' : 'primary'}
                  busy={busy === `draw-${c.id}`}
                  disabled={busy !== null || !style || !c.name.trim()}
                  onClick={() => draw(c)}
                >
                  {c.portraitFile ? 'Redraw' : 'Draw portrait'}
                </Button>
                {c.portraitFile && (
                  <Button
                    variant={c.portraitApproved ? 'ghost' : 'primary'}
                    disabled={busy !== null}
                    onClick={() => act(`ok-${c.id}`, () => projects.approvePortrait(id, c.id, !c.portraitApproved))}
                  >
                    {c.portraitApproved ? 'Accepted ✓ (undo)' : 'Accept'}
                  </Button>
                )}
              </div>
            </div>

            <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
              <Field label="Name">
                <input className={inputClass} value={c.name} onChange={(e) => edit(i, { name: e.target.value })} />
              </Field>
              <Field label="Role">
                <Combo listId="roles" value={c.role} options={options.role} onChange={(v) => edit(i, { role: v })} />
              </Field>
              <Field label="Sex">
                <select className={inputClass} value={c.sex} onChange={(e) => edit(i, { sex: e.target.value })}>
                  {options.sex.map((o) => (
                    <option key={o}>{o}</option>
                  ))}
                </select>
              </Field>
              <Field label="Age">
                <input
                  type="number"
                  min={5}
                  max={120}
                  className={inputClass}
                  value={c.age}
                  onChange={(e) => edit(i, { age: Number(e.target.value) })}
                />
              </Field>
              <Field label="Race">
                <Combo listId="races" value={c.race} options={options.race} onChange={(v) => edit(i, { race: v })} />
              </Field>
              <Field label="Hairstyle">
                <Combo listId="hairstyle" value={c.hairStyle ?? ''} options={options.hairStyle} onChange={(v) => edit(i, { hairStyle: v })} />
              </Field>
              <Field label="Hair colour">
                <Combo listId="hair" value={c.hairColour} options={options.hair} onChange={(v) => edit(i, { hairColour: v })} />
              </Field>
              <Field label="Eye colour">
                <Combo listId="eyes" value={c.eyeColour} options={options.eyes} onChange={(v) => edit(i, { eyeColour: v })} />
              </Field>
              <Field label="Height (cm)">
                <input
                  type="number"
                  min={120}
                  max={230}
                  className={inputClass}
                  value={c.heightCm}
                  onChange={(e) => edit(i, { heightCm: Number(e.target.value) })}
                />
              </Field>
              <Field label="Body style">
                <Combo listId="body" value={c.bodyStyle} options={options.body} onChange={(v) => edit(i, { bodyStyle: v })} />
              </Field>
              <div className="sm:col-span-2 lg:col-span-3">
                <Field label="Special traits" hint="Anything else, e.g. beautiful, charismatic, scar over left eye">
                  <Combo multi listId="traits" value={c.traits} options={options.traits} onChange={(v) => edit(i, { traits: v })} />
                </Field>
              </div>
              <div className="sm:col-span-2 lg:col-span-4">
                <Field
                  label="Key details"
                  hint="What must look the same from every side. Say which side using the character's own left or right, e.g. silver earring in left ear only, scar across right cheek"
                >
                  <input
                    className={inputClass}
                    value={c.keyDetails ?? ''}
                    placeholder="e.g. red ribbon tied on left wrist, braid over right shoulder"
                    onChange={(e) => edit(i, { keyDetails: e.target.value })}
                  />
                </Field>
              </div>
              <div className="sm:col-span-2 lg:col-span-3">
                <Field label="Outfit" hint="Blank = designed from the story theme when the portrait is drawn">
                  <input className={inputClass} value={c.outfit} onChange={(e) => edit(i, { outfit: e.target.value })} />
                </Field>
              </div>
              <div className="flex items-end">
                <Button
                  variant="ghost"
                  disabled={busy !== null}
                  onClick={() => {
                    if (!confirm(`Remove ${c.name || 'this character'}?`)) return
                    setCast((x) => x.filter((_, j) => j !== i))
                    setDirty(true)
                  }}
                >
                  Remove
                </Button>
              </div>
            </div>

            {c.portraitApproved && (
              <div className="border-t border-slate-100 pt-4 md:col-span-2">
                <h4 className="mb-1 font-semibold">Character sheet</h4>
                <p className="mb-3 text-xs text-slate-500">
                  Built from the accepted full-body portrait. Draw the turnaround first and check each view against the key
                  details; redraw a wrong view on its own. The turnaround and outfit sheet go with this character to every
                  panel, and the story picks which outfit they wear in each scene.
                </p>
                <Turnaround
                  projectId={id}
                  c={c}
                  busy={busy}
                  onDraw={(view, note) =>
                    charAction(view ? `view-${view}-${c.id}` : `turn-${c.id}`, () => projects.drawTurnaround(id, c.id, view, note))
                  }
                />
                <div className="mb-3 space-y-2">
                  <div className="grid gap-2 text-sm sm:grid-cols-[160px_1fr_auto]">
                    <span className="self-center font-medium text-slate-700">1. Everyday</span>
                    <span className="self-center text-slate-600">{c.outfit || 'Designed when the portrait was drawn'}</span>
                    <span />
                  </div>
                  {c.outfits.map((o, k) => (
                    <div key={k} className="grid gap-2 sm:grid-cols-[160px_1fr_auto]">
                      <input
                        className={inputClass}
                        value={o.name}
                        placeholder="Name, e.g. Battle gear"
                        onChange={(e) => edit(i, { outfits: c.outfits.map((x, n) => (n === k ? { ...x, name: e.target.value } : x)) })}
                      />
                      <input
                        className={inputClass}
                        value={o.description}
                        placeholder="What it looks like: garments, colours, materials"
                        onChange={(e) =>
                          edit(i, { outfits: c.outfits.map((x, n) => (n === k ? { ...x, description: e.target.value } : x)) })
                        }
                      />
                      <Button variant="ghost" onClick={() => edit(i, { outfits: c.outfits.filter((_, n) => n !== k) })}>
                        Remove
                      </Button>
                    </div>
                  ))}
                </div>
                <div className="mb-4 flex flex-wrap gap-2">
                  <Button
                    busy={busy === `outfits-${c.id}`}
                    disabled={busy !== null}
                    onClick={() => {
                      if (c.outfits.length && !confirm('Replace these outfits with new suggestions?')) return
                      charAction(`outfits-${c.id}`, () => projects.suggestOutfits(id, c.id))
                    }}
                  >
                    Suggest outfits from the story
                  </Button>
                  <Button
                    disabled={busy !== null || c.outfits.length >= 3}
                    onClick={() => edit(i, { outfits: [...c.outfits, { name: '', description: '' }] })}
                  >
                    Add outfit
                  </Button>
                </div>
                <div className="grid gap-4 lg:grid-cols-2">
                  {(
                    [
                      { page: 'expressions', label: 'Expressions', file: c.expressionSheetFile ?? null, ok: true },
                      { page: 'poses', label: 'Poses', file: c.poseSheetFile, ok: true },
                      { page: 'outfits', label: 'Outfits', file: c.outfitSheetFile, ok: c.outfits.some((o) => o.description.trim()) },
                    ] as const
                  ).map((sheet) => (
                    <div key={sheet.page}>
                      <div className="flex aspect-video items-center justify-center overflow-hidden rounded-lg bg-slate-100">
                        {sheet.file ? (
                          <a href={projects.file(id, sheet.file)} target="_blank" rel="noreferrer" className="h-full w-full">
                            <img src={projects.file(id, sheet.file)} alt={sheet.label} className="h-full w-full object-contain" />
                          </a>
                        ) : (
                          <span className="px-4 text-center text-xs text-slate-400">
                            {sheet.ok ? `No ${sheet.label.toLowerCase()} sheet yet` : 'Add or suggest outfits first'}
                          </span>
                        )}
                      </div>
                      <Button
                        className="mt-2"
                        variant={sheet.file ? 'secondary' : 'primary'}
                        busy={busy === `sheet-${sheet.page}-${c.id}`}
                        disabled={busy !== null || !sheet.ok}
                        onClick={() => charAction(`sheet-${sheet.page}-${c.id}`, () => projects.drawSheet(id, c.id, sheet.page))}
                      >
                        {sheet.file ? `Redraw ${sheet.label.toLowerCase()}` : `Draw ${sheet.label.toLowerCase()} sheet`} (2K, ~$0.08)
                      </Button>
                    </div>
                  ))}
                </div>

                <h4 className="mb-1 mt-6 font-semibold">Development over the story</h4>
                <p className="mb-3 text-xs text-slate-500">
                  How {c.name || 'this character'} looks later on, e.g. leaner and plain at first, muscular and striking after
                  training. Planning the story arc fills these in. Panels from that part of the story on use the new look.
                </p>
                <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
                  {c.stages.map((st, k) => {
                    const setStage = (patch: Partial<typeof st>) =>
                      edit(i, { stages: c.stages.map((x, n) => (n === k ? { ...x, ...patch } : x)) })
                    return (
                      <div key={st.id} className="rounded-lg border border-slate-200 p-3">
                        <div className="mb-2 flex aspect-[3/4] items-center justify-center overflow-hidden rounded-md bg-slate-100">
                          {st.portraitFile ? (
                            <img src={projects.file(id, st.portraitFile)} alt={st.label} className="h-full w-full object-cover" />
                          ) : (
                            <span className="text-xs text-slate-400">Not drawn yet</span>
                          )}
                        </div>
                        <div className="mb-2 grid grid-cols-[1fr_90px] gap-2">
                          <input className={inputClass} value={st.label} placeholder="Label, e.g. After awakening" onChange={(e) => setStage({ label: e.target.value })} />
                          <input
                            type="number"
                            min={1}
                            className={inputClass}
                            title="From story part"
                            value={st.fromPart}
                            onChange={(e) => setStage({ fromPart: Number(e.target.value) || 1 })}
                          />
                        </div>
                        <textarea
                          className={`${inputClass} mb-2 h-20`}
                          value={st.changes}
                          placeholder="What changes: body, face, hair, aura..."
                          onChange={(e) => setStage({ changes: e.target.value })}
                        />
                        <div className="flex flex-wrap gap-2">
                          <Button
                            variant={st.portraitFile ? 'secondary' : 'primary'}
                            busy={busy === `stage-${st.id}`}
                            disabled={busy !== null || !st.changes.trim()}
                            onClick={() => charAction(`stage-${st.id}`, () => projects.drawStage(id, c.id, st.id))}
                          >
                            {st.portraitFile ? 'Redraw' : 'Draw this look'} ($0.0075)
                          </Button>
                          <Button variant="ghost" onClick={() => edit(i, { stages: c.stages.filter((_, n) => n !== k) })}>
                            Remove
                          </Button>
                        </div>
                      </div>
                    )
                  })}
                </div>
                <Button
                  className="mt-3"
                  disabled={busy !== null}
                  onClick={() =>
                    edit(i, {
                      stages: [
                        ...c.stages,
                        { id: Math.random().toString(16).slice(2, 8), label: '', fromPart: 2, changes: '', portraitFile: null },
                      ],
                    })
                  }
                >
                  Add a later look
                </Button>
              </div>
            )}
          </article>
        ))}
      </div>

      {cast.length > 0 && (
        <VoicesSection project={project} cast={cast} edit={edit} run={run} />
      )}

      <PronunciationSection project={project} setProject={setProject} run={run} />

      {cast.length > 0 && (
        <div className="mt-6 flex justify-end">
          <Button
            variant="primary"
            disabled={busy !== null}
            onClick={async () => {
              if (dirty && !(await save())) return
              location.hash = `#/p/${id}/voice`
            }}
          >
            Next: voice
          </Button>
        </div>
      )}
    </div>
  )
}

/**
 * How the narrator says names and made-up words. Only the text sent to the voice is respelled; panel narration and
 * captions keep the real spelling.
 */
function PronunciationSection({ project, setProject, run }: StepProps) {
  const id = project.id
  const [list, setList] = useState<Pronunciation[]>(project.pronunciations ?? [])
  const [dirty, setDirty] = useState(false)
  const [busy, setBusy] = useState(false)
  const [playing, setPlaying] = useState<number | null>(null)
  const [error, setError] = useState<string | null>(null)
  const audio = useRef<HTMLAudioElement | null>(null)
  // Blank rows stay on screen while being filled in; the server stores only rows with a word.
  const saveState = useAutosave(list, async (l) => setProject(await projects.savePronunciations(id, l)), dirty)

  // Take server changes unless there are edits on screen.
  useEffect(() => {
    if (!dirty) setList(project.pronunciations ?? [])
  }, [project.pronunciations, dirty])

  useEffect(() => () => audio.current?.pause(), [])

  function edit(i: number, patch: Partial<Pronunciation>) {
    setList((l) => l.map((x, j) => (j === i ? { ...x, ...patch } : x)))
    setDirty(true)
  }

  async function suggest() {
    setBusy(true)
    await run(async () => {
      if (dirty) await projects.savePronunciations(id, list)
      const p = await projects.suggestPronunciations(id)
      setList(p.pronunciations)
      setDirty(false)
      return p
    })
    setBusy(false)
  }

  async function listen(i: number) {
    audio.current?.pause()
    if (playing === i) {
      setPlaying(null)
      return
    }
    const text = (list[i].sayAs || list[i].word).trim()
    if (!text) return
    setError(null)
    setPlaying(i)
    try {
      const url = URL.createObjectURL(await projects.pronunciationSample(id, text))
      const a = new Audio(url)
      a.onended = () => {
        URL.revokeObjectURL(url)
        setPlaying((n) => (n === i ? null : n))
      }
      audio.current = a
      await a.play()
    } catch (e) {
      setError(`Could not play the sample: ${(e as Error).message}`)
      setPlaying(null)
    }
  }

  return (
    <section className="mt-8 rounded-xl border border-slate-200 bg-white p-4" data-help="chars-pronunciation">
      <div className="mb-1 flex flex-wrap items-center justify-between gap-3">
        <h3 className="font-semibold">Pronunciation</h3>
        <SaveBadge state={dirty ? saveState : 'saved'} />
      </div>
      <p className="mb-3 text-sm text-slate-500">
        How the narrator should say names and made-up words, e.g. Hae-in said as "Heh-in". Before each line is voiced,
        every listed word (whole word, any capitals) is swapped for its spoken spelling. Captions and the story text keep
        the real spelling.
      </p>
      <p className="mb-3 rounded-lg bg-amber-50 p-3 text-sm text-amber-900">
        Lines already recorded keep the old pronunciation until they are recorded again: use "Re-record line" on a panel, or
        make the part again with the story reused (that records only lines without a recording).
      </p>
      {error && <p className="mb-3 text-sm text-red-600">{error}</p>}

      {list.length > 0 && (
        <div className="mb-3 space-y-2">
          <div className="hidden gap-2 text-xs font-medium text-slate-500 sm:grid sm:grid-cols-[1fr_1fr_5.5rem_5rem]">
            <span>Word as written</span>
            <span>Say it as</span>
          </div>
          {list.map((x, i) => (
            <div key={i} className="grid gap-2 sm:grid-cols-[1fr_1fr_5.5rem_5rem]">
              <input className={inputClass} value={x.word} placeholder="e.g. Hae-in" onChange={(e) => edit(i, { word: e.target.value })} />
              <input className={inputClass} value={x.sayAs} placeholder="e.g. Heh-in" onChange={(e) => edit(i, { sayAs: e.target.value })} />
              <Button disabled={!(x.sayAs || x.word).trim()} onClick={() => listen(i)} title="Hear it in the chosen voice">
                {playing === i ? 'Stop' : 'Listen'}
              </Button>
              <Button
                variant="ghost"
                onClick={() => {
                  setList((l) => l.filter((_, j) => j !== i))
                  setDirty(true)
                }}
              >
                Remove
              </Button>
            </div>
          ))}
        </div>
      )}

      <div className="flex flex-wrap gap-2">
        <Button busy={busy} disabled={busy || !project.premise.trim()} onClick={suggest}>
          Suggest pronunciations
        </Button>
        <Button
          onClick={() => {
            setList((l) => [...l, { word: '', sayAs: '' }])
            setDirty(true)
          }}
        >
          Add word
        </Button>
      </div>
    </section>
  )
}

/** Main characters say their quoted lines in their own voices; the narrator reads the rest. */
function VoicesSection({
  project,
  cast,
  edit,
  run,
}: {
  project: Project
  cast: Character[]
  edit: (i: number, patch: Partial<Character>) => void
  run: StepProps['run']
}) {
  const [list, setList] = useState<VoiceList | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [playing, setPlaying] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const audio = useRef<HTMLAudioElement | null>(null)
  const on = project.characterVoices

  useEffect(() => {
    if (!on || list) return
    api.voices().then(setList).catch((e: Error) => setError(e.message))
  }, [on, list])

  useEffect(() => () => audio.current?.pause(), [])

  async function listen(voiceId: string) {
    audio.current?.pause()
    if (playing === voiceId) return setPlaying(null)
    setError(null)
    setPlaying(voiceId)
    try {
      const v = list?.voices.find((x) => x.id === voiceId)
      if (v && !v.hasSample) {
        await api.recordSample(voiceId)
        setList((l) => l && { ...l, voices: l.voices.map((x) => (x.id === voiceId ? { ...x, hasSample: true } : x)) })
      }
      const a = new Audio(api.sampleUrl(voiceId))
      a.onended = () => setPlaying((n) => (n === voiceId ? null : n))
      audio.current = a
      await a.play()
    } catch (e) {
      setError(`Could not play the sample: ${(e as Error).message}`)
      setPlaying(null)
    }
  }

  async function toggle(enabled: boolean) {
    setBusy(true)
    await run(() => projects.setCharacterVoices(project.id, enabled))
    setBusy(false)
  }

  const narrator = list?.selected
  const name = (id: string) => list?.voices.find((v) => v.id === id)?.name ?? id
  const voiced = cast.filter((c) => c.voice).length

  return (
    <section className="mt-8 rounded-xl border border-slate-200 bg-white p-4" data-help="chars-voices">
      <div className="mb-1 flex flex-wrap items-center justify-between gap-3">
        <h3 className="font-semibold">Character voices</h3>
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" checked={on} disabled={busy} onChange={(e) => toggle(e.target.checked)} />
          Main characters speak in their own voices
        </label>
      </div>
      <p className="mb-3 text-sm text-slate-500">
        When on, the writer gives characters with a voice an occasional short line in quotes (about one panel in three),
        and that line is read in their voice while the narrator reads the rest. Each voiced line is an extra recording,
        which counts toward the free voice model's daily limit. Applies to panels written after you switch it on; use
        "Write it again" on a part to add dialogue to it.
      </p>
      {on && (
        <>
          {error && <p className="mb-3 text-sm text-red-600">{error}</p>}
          {!list && !error && <p className="text-sm text-slate-500">Loading voices...</p>}
          {list && (
            <div className="space-y-2">
              {cast.map((c, i) => (
                <div key={c.id} className="grid items-center gap-2 sm:grid-cols-[10rem_1fr_5rem]">
                  <span className="truncate text-sm font-medium">{c.name || 'Unnamed'}</span>
                  <select className={inputClass} value={c.voice ?? ''} onChange={(e) => edit(i, { voice: e.target.value || null })}>
                    <option value="">No voice of their own (narrator reads their lines)</option>
                    {list.voices.map((v) => (
                      <option key={v.id} value={v.id}>
                        {v.name ?? v.id}
                        {v.id === narrator ? ' (the narrator)' : ''}
                      </option>
                    ))}
                  </select>
                  <Button disabled={!c.voice} onClick={() => c.voice && listen(c.voice)}>
                    {playing && playing === c.voice ? 'Stop' : 'Listen'}
                  </Button>
                </div>
              ))}
              {voiced === 0 && (
                <p className="text-sm text-amber-700">Pick a voice for at least one character, or the narrator reads everything.</p>
              )}
              {cast.some((c) => c.voice && c.voice === narrator) && (
                <p className="text-sm text-amber-700">
                  A character shares the narrator's voice ({narrator && name(narrator)}), so their lines won't stand out.
                </p>
              )}
              <p className="text-xs text-slate-500">
                Voices from the Voices page ({list.model}). Choices save with the cast.
              </p>
            </div>
          )}
        </>
      )}
    </section>
  )
}

const VIEWS = [
  { key: 'threequarter', label: 'Three-quarter' },
  { key: 'side', label: 'Side' },
  { key: 'back', label: 'Back' },
] as const

/** Front (the portrait), three-quarter, side and back views, each redrawable on its own, with the colour swatches. */
function Turnaround({
  projectId,
  c,
  busy,
  onDraw,
}: {
  projectId: string
  c: Character
  busy: string | null
  onDraw: (view?: string, note?: string) => void
}) {
  const [notes, setNotes] = useState<Record<string, string>>({})
  const views = c.views ?? {}
  const any = Object.keys(views).length > 0
  const frames = [{ key: 'front', label: 'Front (portrait)', file: c.portraitFile }, ...VIEWS.map((v) => ({ ...v, file: views[v.key] ?? null }))]
  return (
    <div className="mb-6 rounded-lg border border-slate-200 p-3" data-help="chars-turnaround">
      <div className="mb-2 flex flex-wrap items-center justify-between gap-2">
        <h5 className="font-semibold">Turnaround</h5>
        <Button
          variant={any ? 'secondary' : 'primary'}
          busy={busy === `turn-${c.id}`}
          disabled={busy !== null}
          onClick={() => {
            if (any && !confirm('Redraw all three views?')) return
            onDraw()
          }}
        >
          {any ? 'Redraw all views' : 'Draw turnaround'} (~$0.05)
        </Button>
      </div>
      {c.keyDetails?.trim() ? (
        <p className="mb-3 rounded bg-sky-50 p-2 text-xs text-sky-900">
          Check every view shows: <strong>{c.keyDetails}</strong>. In the front view the character's left is on your right; in
          the side view only their left side shows; in the back view their left is on your left.
        </p>
      ) : (
        <p className="mb-3 rounded bg-amber-50 p-2 text-xs text-amber-900">
          Add key details above (an earring, scar or braid and which side it's on) so every view keeps them in place.
        </p>
      )}
      <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
        {frames.map((f) => (
          <div key={f.key}>
            <div className="flex aspect-[3/4] items-center justify-center overflow-hidden rounded bg-slate-100">
              {f.file ? (
                <a href={projects.file(projectId, f.file)} target="_blank" rel="noreferrer" className="h-full w-full">
                  <img src={projects.file(projectId, f.file)} alt={f.label} className="h-full w-full object-contain" />
                </a>
              ) : (
                <span className="px-2 text-center text-xs text-slate-400">Not drawn yet</span>
              )}
            </div>
            <p className="mt-1 text-xs font-medium text-slate-600">{f.label}</p>
            {f.key !== 'front' && any && (
              <div className="mt-1 space-y-1">
                {f.file && <input
                  className={inputClass + ' text-xs'}
                  placeholder="What's wrong? e.g. earring on wrong ear"
                  value={notes[f.key] ?? ''}
                  onChange={(e) => setNotes((n) => ({ ...n, [f.key]: e.target.value }))}
                />}
                <Button
                  variant="secondary"
                  busy={busy === `view-${f.key}-${c.id}`}
                  disabled={busy !== null}
                  onClick={() => onDraw(f.key, notes[f.key])}
                >
                  {f.file ? 'Redraw this view' : 'Draw this view'} ($0.015)
                </Button>
              </div>
            )}
          </div>
        ))}
      </div>
      {(c.palette ?? []).length > 0 && (
        <div className="mt-3 flex flex-wrap gap-3">
          {c.palette!.map((w) => (
            <div key={w.name + w.hex} className="flex items-center gap-1 text-xs text-slate-600">
              <span className="inline-block h-5 w-5 rounded border border-slate-300" style={{ background: w.hex }} />
              {w.name} <span className="text-slate-400">{w.hex}</span>
            </div>
          ))}
        </div>
      )}
      {c.turnaroundFile && (
        <a
          href={projects.file(projectId, c.turnaroundFile)}
          target="_blank"
          rel="noreferrer"
          className="mt-2 inline-block text-xs text-sky-700 underline"
        >
          Open the whole turnaround sheet
        </a>
      )}
    </div>
  )
}
