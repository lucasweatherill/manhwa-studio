import { useState } from 'react'
import { inputClass } from '../ui'

/** Popular manhwa (Korean), manga (Japanese) and manhua (Chinese) genres, grouped for picking one main genre. */
export const genreGroups: { name: string; items: string[] }[] = [
  {
    name: 'Action and fantasy',
    items: [
      'Action', 'Sci-fi action', 'Fantasy adventure', 'Dark fantasy', 'Murim / martial arts', 'Cultivation (wuxia / xianxia)',
      'Hunter / dungeon gates', 'Tower climbing', 'Isekai (another world)', 'Game world / VRMMO', 'Superpowers / heroes',
      'Mecha', 'Space opera', 'Post-apocalyptic', 'Zombie survival', 'Military / war',
    ],
  },
  {
    name: 'Romance and drama',
    items: [
      'Romance', 'Romantic fantasy (royal court)', 'Romantic comedy', 'Historical drama (Joseon / imperial court)',
      'Office / workplace', 'School life', 'Slice of life', 'Family drama', 'Idol / entertainment industry', 'Sports',
      'Cooking / food',
    ],
  },
  {
    name: 'Dark and mystery',
    items: [
      'Horror', 'Thriller', 'Psychological', 'Mystery / detective', 'Crime / gangster', 'Revenge drama', 'Death game',
      'Supernatural', 'Mythology / gods and demons',
    ],
  },
  { name: 'Light', items: ['Comedy', 'Parody', 'Cozy fantasy'] },
]

/** Common tropes and themes; pick any number. */
export const themes = [
  'Regression (second chance after death)', 'Reincarnation', 'Transmigrated into a novel', 'Revenge', 'Betrayal',
  'System / status window', 'Weakest to strongest', 'Overpowered protagonist', 'Hidden identity', 'Return of a legend',
  'Academy', 'Guilds and rankings', 'Monster taming', 'Necromancer', 'Sword master', 'Demon king', 'Villainess',
  'Contract marriage', 'Enemies to lovers', 'Childhood friends', 'Love triangle', 'Chaebol / rich family',
  'Court intrigue', 'Found family', 'Time loop', 'End of the world countdown', 'Underdog', 'Rivalry', 'Survival',
  'Heist', 'Redemption',
]

const allGenres = genreGroups.flatMap((g) => g.items)

/** The genre is stored as one string, "Main genre, theme, theme, own words", and sent to the story prompts as is. */
function parse(value: string) {
  const parts = value.split(',').map((s) => s.trim()).filter(Boolean)
  const genre = parts.find((p) => allGenres.includes(p)) ?? ''
  const picked = parts.filter((p) => themes.includes(p))
  const own = parts.filter((p) => p !== genre && !themes.includes(p)).join(', ')
  return { genre, picked, own }
}

export default function GenrePicker({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const initial = parse(value)
  const [genre, setGenre] = useState(initial.genre)
  const [picked, setPicked] = useState<string[]>(initial.picked)
  const [own, setOwn] = useState(initial.own)

  function update(next: { genre?: string; picked?: string[]; own?: string }) {
    const g = next.genre ?? genre
    const t = next.picked ?? picked
    const o = next.own ?? own
    setGenre(g)
    setPicked(t)
    setOwn(o)
    onChange([g, ...t, o.trim()].filter(Boolean).join(', '))
  }

  const chip = (on: boolean) =>
    `rounded-full border px-3 py-1 text-xs ${on ? 'border-indigo-600 bg-indigo-600 text-white' : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50'}`

  return (
    <div className="space-y-4 rounded-xl border border-slate-200 bg-white p-4">
      <div>
        <p className="mb-2 text-sm font-medium text-slate-700">Main genre (pick one)</p>
        <div className="space-y-3">
          {genreGroups.map((g) => (
            <div key={g.name}>
              <p className="mb-1 text-xs uppercase tracking-wide text-slate-500">{g.name}</p>
              <div className="flex flex-wrap gap-2">
                {g.items.map((item) => (
                  <button
                    key={item}
                    type="button"
                    className={chip(genre === item)}
                    onClick={() => update({ genre: genre === item ? '' : item })}
                  >
                    {item}
                  </button>
                ))}
              </div>
            </div>
          ))}
        </div>
      </div>
      <div>
        <p className="mb-2 text-sm font-medium text-slate-700">Themes and tropes (pick any)</p>
        <div className="flex flex-wrap gap-2">
          {themes.map((t) => {
            const on = picked.includes(t)
            return (
              <button
                key={t}
                type="button"
                className={chip(on)}
                onClick={() => update({ picked: on ? picked.filter((x) => x !== t) : [...picked, t] })}
              >
                {t}
              </button>
            )
          })}
        </div>
      </div>
      <div>
        <p className="mb-1 text-sm font-medium text-slate-700">Your own words (optional)</p>
        <input
          className={inputClass}
          value={own}
          placeholder="e.g. cyberpunk Seoul, 1990s, space pirates"
          onChange={(e) => update({ own: e.target.value })}
        />
      </div>
      <p className="text-xs text-slate-500">
        Sent to the story and art prompts as: <span className="font-medium text-slate-700">{value || 'nothing yet'}</span>
      </p>
    </div>
  )
}
