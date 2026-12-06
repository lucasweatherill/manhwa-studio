import { useEffect, useRef, useState } from 'react'
import { projects, type Character } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, Combo, Field, inputClass, SaveBadge, useAutosave } from '../ui'

const MAX = 10
const options = {
  role: ['Main character', 'Love interest', 'Rival', 'Villain', 'Mentor', 'Sidekick', 'Family member'],
  sex: ['Male', 'Female'],
  race: ['East Asian', 'South Asian', 'Southeast Asian', 'White', 'Black', 'Latino', 'Middle Eastern', 'Mixed', 'Elf', 'Demon', 'Android'],
  hair: ['Black', 'Dark brown', 'Brown', 'Blonde', 'Platinum', 'Red', 'Auburn', 'Silver', 'White', 'Blue', 'Pink', 'Purple', 'Green'],
  eyes: ['Brown', 'Dark brown', 'Black', 'Blue', 'Green', 'Grey', 'Hazel', 'Amber', 'Red', 'Gold', 'Violet'],
  body: ['Slim', 'Athletic', 'Muscular', 'Average', 'Curvy', 'Stocky', 'Heavy-set', 'Petite'],
  traits: [
    'beautiful', 'handsome', 'cute', 'buxom', 'charismatic', 'elegant', 'rugged', 'mysterious', 'intimidating',
    'cold stare', 'gentle smile', 'always smiling', 'regal bearing', 'scar over left eye', 'tattooed arms', 'freckles',
    'glasses', 'eyepatch', 'pierced ears', 'long flowing hair', 'messy hair', 'glowing eyes',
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
  eyeColour: 'Brown',
  heightCm: 175,
  bodyStyle: 'Athletic',
  traits: '',
  outfit: '',
  portraitFile: null,
  portraitApproved: false,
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

  const style = project.chosenStyle != null ? project.styles[project.chosenStyle] : null
  const approved = cast.filter((c) => c.portraitApproved).length

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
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
        Draw one portrait at a time ($0.0075 each). Redraw until you like it, then accept it. Accepted portraits are
        used as the reference for that character in every panel. Leave the outfit blank to have one designed from your
        story's theme.
      </p>

      <div className="space-y-4">
        {cast.map((c, i) => (
          <article key={c.id} className="grid gap-4 rounded-xl border border-slate-200 bg-white p-4 md:grid-cols-[220px_1fr]">
            <div>
              <div className="flex aspect-[3/4] items-center justify-center overflow-hidden rounded-lg bg-slate-100">
                {c.portraitFile ? (
                  <img src={projects.file(id, c.portraitFile)} alt={c.name} className="h-full w-full object-cover" />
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
          </article>
        ))}
      </div>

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
