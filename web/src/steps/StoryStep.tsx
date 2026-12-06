import { useState } from 'react'
import { projects, type StoryFields } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, Combo, Field, inputClass } from '../ui'

const genres = ['Sci-fi action', 'Fantasy adventure', 'Dark fantasy', 'Murim / martial arts', 'Modern action', 'Romance drama', 'Horror', 'Regression / revenge', 'System / dungeon hunter', 'Historical drama', 'Comedy']
const narrationStyles = ['Hype recap', 'Clear and faithful', 'Explainer', 'Light and funny', 'Dark and dramatic']

export default function StoryStep({ project, run }: StepProps) {
  const [form, setForm] = useState<StoryFields>({
    title: project.title,
    genre: project.genre,
    premise: project.premise,
    narrationStyle: project.narrationStyle,
    targetMinutes: project.targetMinutes,
    wordsPerPanel: project.wordsPerPanel,
  })
  const [saving, setSaving] = useState(false)
  const set = (patch: Partial<StoryFields>) => setForm({ ...form, ...patch })

  const words = form.targetMinutes * 150
  const panels = Math.max(5, Math.round(words / Math.max(5, form.wordsPerPanel)))

  async function save() {
    setSaving(true)
    const ok = await run(() => projects.saveStory(project.id, form))
    setSaving(false)
    if (ok) window.location.hash = `#/p/${project.id}/style`
  }

  return (
    <div className="grid gap-6 lg:grid-cols-3">
      <div className="space-y-4 lg:col-span-2">
        <Field label="Title">
          <input className={inputClass} value={form.title} onChange={(e) => set({ title: e.target.value })} />
        </Field>
        <Field label="Genre and theme" hint="Pick one or type your own. The art style and outfits are based on it.">
          <Combo listId="genres" value={form.genre} options={genres} onChange={(genre) => set({ genre })} />
        </Field>
        <Field label="Premise" hint="A paragraph is enough: who, where, what goes wrong, what's at stake.">
          <textarea
            className={`${inputClass} h-40`}
            value={form.premise}
            onChange={(e) => set({ premise: e.target.value })}
            placeholder="A disgraced starship pilot is given one last mission: fly a stolen prototype through a blockade..."
          />
        </Field>
        <Field label="Narration style">
          <Combo listId="narration" value={form.narrationStyle} options={narrationStyles} onChange={(narrationStyle) => set({ narrationStyle })} />
        </Field>
        <div className="grid grid-cols-2 gap-4">
          <Field label="Episode length (spoken minutes)">
            <input
              type="number"
              min={1}
              max={60}
              className={inputClass}
              value={form.targetMinutes}
              onChange={(e) => set({ targetMinutes: Number(e.target.value) || 1 })}
            />
          </Field>
          <Field label="Words per panel" hint="20 to 25 suits recap videos">
            <input
              type="number"
              min={8}
              max={60}
              className={inputClass}
              value={form.wordsPerPanel}
              onChange={(e) => set({ wordsPerPanel: Number(e.target.value) || 22 })}
            />
          </Field>
        </div>
        <Button variant="primary" busy={saving} disabled={!form.premise.trim()} onClick={save}>
          Save and choose an art style
        </Button>
      </div>
      <aside className="h-fit rounded-xl border border-slate-200 bg-white p-4 text-sm">
        <h3 className="mb-2 font-semibold">This episode</h3>
        <dl className="space-y-1 text-slate-700">
          <div className="flex justify-between"><dt>Narration</dt><dd>~{words.toLocaleString()} words at 150 wpm</dd></div>
          <div className="flex justify-between"><dt>Panels</dt><dd>~{panels}</dd></div>
          <div className="flex justify-between"><dt>Seconds per panel</dt><dd>~{((form.wordsPerPanel / 150) * 60).toFixed(1)}</dd></div>
          <div className="flex justify-between"><dt>Panel images</dt><dd>~${(panels * 0.0075).toFixed(2)} to ${(panels * 0.015).toFixed(2)}</dd></div>
        </dl>
        <p className="mt-3 text-xs text-slate-500">
          Image prices are FLUX 3.1 1K, fast or quality, at the current 50% promotional rate. A 100,000-word series is
          about {Math.round(100000 / Math.max(1, words))} episodes of this length.
        </p>
      </aside>
    </div>
  )
}
