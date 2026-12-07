import { useState } from 'react'
import { projects, type StoryFields } from '../api'
import type { StepProps } from '../ProjectPage'
import { Button, Combo, Field, SaveBadge, inputClass, useAutosave } from '../ui'
import GenrePicker from './GenrePicker'
import { fandomDefaults } from './fandoms'
import ContentPicker from './ContentPicker'
import PreviouslyPanel from './PreviouslyPanel'

/** Narration styles with an example line each. The name is what the story prompt receives. */
const narrationGuide: { name: string; about: string; example: string }[] = [
  { name: 'Hype recap', about: 'Fast, punchy, cliffhanger after cliffhanger. The classic manhwa recap channel voice.', example: 'He was the weakest hunter alive. Then the system chose him, and everything changed.' },
  { name: 'Epic storyteller', about: 'Grand and cinematic, like a movie trailer or a legend being told.', example: 'In an age when gates tore the sky open, one boy would rise to close them all.' },
  { name: 'Dark and dramatic', about: 'Slow, heavy, tense. Suits revenge, horror and tragedy.', example: 'They buried him with his family. They should have made sure he was dead.' },
  { name: 'Clear and faithful', about: 'Calm, plain retelling that follows the events closely, no hype.', example: 'After the exam, Jin returned home and found a message waiting on his screen.' },
  { name: 'First person (the hero tells it)', about: 'The main character narrates their own story. Personal and immersive.', example: 'I was the kid everyone stepped over. Until the day the floor gave way beneath me.' },
  { name: 'Inner monologue', about: 'Third person narration mixed with the hero\'s thoughts in short asides.', example: 'Jin stared at the blue window. Level one? Seriously? Fine. Let\'s see how far it goes.' },
  { name: 'Light and funny', about: 'Playful, sarcastic, pokes fun at the tropes. Suits comedy and rom-com.', example: 'Our hero has one skill: dodging. Dodging monsters, dodging rent, dodging his feelings.' },
  { name: 'Romantic and emotional', about: 'Warm, soft and heartfelt. Lingers on glances and feelings.', example: 'She told herself it was only a contract. So why did her heart race when he smiled?' },
  { name: 'Mystery and suspense', about: 'Withholds and teases. Plants questions the viewer wants answered.', example: 'Nobody noticed the girl in the back row. Nobody, except the thing that was hunting her.' },
  { name: 'Explainer', about: 'Breaks down the world, power system and rules as the story goes. Good for complex settings.', example: 'Hunters are ranked E to S. An E-rank dies to a goblin. Jin was an E-rank. Until today.' },
  { name: 'Documentary', about: 'Detached, factual, like a historian or nature documentary.', example: 'In the third year of the gate crisis, the academy accepted its least promising student.' },
]
const narrationStyles = narrationGuide.map((n) => n.name)

export default function StoryStep({ project, setProject, run }: StepProps) {
  const [form, setForm] = useState<StoryFields>({
    // A new story's default title shows as a grey placeholder, so typing replaces it.
    title: project.title === 'Untitled story' ? '' : project.title,
    genre: project.genre,
    premise: project.premise,
    narrationStyle: project.narrationStyle,
    content: project.content ?? { youTubeSafe: true, romance: 'none', revealingOutfits: false, graphicViolence: false, strongLanguage: false },
    targetMinutes: project.targetMinutes,
    wordsPerPanel: project.wordsPerPanel,
  })
  const [saving, setSaving] = useState(false)
  const set = (patch: Partial<StoryFields>) => setForm((f) => ({ ...f, ...patch }))
  const saveState = useAutosave(form, (f) => projects.saveStory(project.id, f).then(setProject))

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
        <Field label="Title" help="story-title">
          <input className={inputClass} value={form.title} placeholder="Untitled story" onChange={(e) => set({ title: e.target.value })} />
        </Field>
        <div className="text-sm" data-help="story-genre">
          <span className="mb-1 block font-medium text-slate-700">Genre and theme</span>
          <GenrePicker
            value={form.genre}
            onChange={(genre) => set({ genre })}
            onFandom={(world) => fandomDefaults[world] && set({ narrationStyle: fandomDefaults[world].narration })}
          />
          <span className="mt-1 block text-xs text-slate-500">The art style samples and character outfits are based on this.</span>
        </div>
        <div data-help="story-content"><ContentPicker value={form.content} onChange={(content) => set({ content })} /></div>
        {project.previously && <PreviouslyPanel project={project} setProject={setProject} previously={project.previously} />}
        <Field label="Premise" help="story-premise" hint="A paragraph is enough: who, where, what goes wrong, what's at stake.">
          <textarea
            className={`${inputClass} h-40`}
            value={form.premise}
            onChange={(e) => set({ premise: e.target.value })}
            placeholder="A disgraced starship pilot is given one last mission: fly a stolen prototype through a blockade..."
          />
        </Field>
        <Field label="Narration style" help="story-narration">
          <Combo listId="narration" value={form.narrationStyle} options={narrationStyles} onChange={(narrationStyle) => set({ narrationStyle })} />
        </Field>
        {(() => {
          const n = narrationGuide.find((g) => g.name === form.narrationStyle)
          return n ? (
            <div className="-mt-2 rounded-lg bg-slate-50 p-3 text-sm">
              <p className="text-slate-700">{n.about}</p>
              <p className="mt-1 italic text-slate-500">"{n.example}"</p>
            </div>
          ) : null
        })()}
        <div className="grid grid-cols-2 gap-4" data-help="story-length">
          <Field label="Story length (spoken minutes, up to 600)">
            <input
              type="number"
              min={1}
              max={600}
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
          Next: choose an art style
        </Button>
        <span className="ml-3"><SaveBadge state={saveState} /></span>
      </div>
      <aside className="h-fit rounded-xl border border-slate-200 bg-white p-4 text-sm" data-help="story-summary">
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
