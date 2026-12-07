import { useState } from 'react'
import { inputClass } from '../ui'
import { fandomDefaults } from './fandoms'

/** Popular manhwa (Korean), manga (Japanese) and manhua (Chinese) genres, grouped; pick any number. */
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
  {
    name: 'Fan fiction',
    items: [
      'Fan fiction: Harry Potter', 'Fan fiction: Star Wars', 'Fan fiction: Marvel', 'Fan fiction: DC', 'Fan fiction: Lord of the Rings',
      'Fan fiction: Game of Thrones', 'Fan fiction: The Witcher', 'Fan fiction: Percy Jackson', 'Fan fiction: Hunger Games',
      'Fan fiction: Twilight', 'Fan fiction: Star Trek', 'Fan fiction: Doctor Who', 'Fan fiction: Pokemon', 'Fan fiction: Naruto',
      'Fan fiction: One Piece', 'Fan fiction: Dragon Ball', 'Fan fiction: Attack on Titan', 'Fan fiction: Demon Slayer',
      'Fan fiction: Jujutsu Kaisen', 'Fan fiction: My Hero Academia', 'Fan fiction: Solo Leveling', 'Fan fiction: Avatar: The Last Airbender',
      'Fan fiction: Minecraft', 'Fan fiction: Sherlock Holmes', 'Fan fiction: Greek mythology',
    ],
  },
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

/**
 * Stored as one string and sent to the story and art prompts as is:
 * "Genres: A, B. Themes and tropes: X, Y. Also: own words". Older plain lists ("A, X, own") still load.
 */
function parse(value: string) {
  const structured = /Genres?:|Themes and tropes:|Also:/.test(value)
  const own = structured
    ? (value.match(/Also:\s*(.*)$/)?.[1] ?? '').replace(/\.$/, '')
    : value
        .split(',')
        .map((s) => s.trim())
        .filter((p) => p && !allGenres.includes(p) && !themes.includes(p))
        .join(', ')
  const body = structured ? value.replace(/Also:.*$/, '') : value
  const has = (item: string) => body.split(/[,.]/).map((s) => s.replace(/^.*?:/, '').trim()).includes(item)
  return { genres: allGenres.filter(has), picked: themes.filter(has), own }
}

function compose(genres: string[], picked: string[], own: string) {
  const parts = []
  if (genres.length) parts.push(`Genres: ${genres.join(', ')}.`)
  if (picked.length) parts.push(`Themes and tropes: ${picked.join(', ')}.`)
  if (own.trim()) parts.push(`Also: ${own.trim()}`)
  return parts.join(' ')
}

const toggle = (list: string[], item: string) => (list.includes(item) ? list.filter((x) => x !== item) : [...list, item])

export default function GenrePicker({
  value,
  onChange,
  onFandom,
}: {
  value: string
  onChange: (v: string) => void
  /** Called when a fan fiction world is newly picked, so the form can set fitting defaults. */
  onFandom?: (world: string) => void
}) {
  const initial = parse(value)
  const [genres, setGenres] = useState<string[]>(initial.genres)
  const [picked, setPicked] = useState<string[]>(initial.picked)
  const [own, setOwn] = useState(initial.own)
  const [applied, setApplied] = useState<string | null>(null)

  /** Picking a fan fiction world fills in fitting genres and themes (only if none are picked yet). */
  function pickGenre(item: string) {
    const on = !genres.includes(item)
    const world = item.startsWith('Fan fiction: ') ? item.slice('Fan fiction: '.length) : null
    const d = on && world ? fandomDefaults[world] : undefined
    if (!d || !world) {
      update({ genres: toggle(genres, item) })
      return
    }
    // The world leads; one world at a time.
    const others = genres.filter((g) => !g.startsWith('Fan fiction: '))
    const nextGenres = [item, ...others, ...d.genres.filter((g) => !others.includes(g))]
    update({ genres: nextGenres, picked: picked.length ? picked : d.themes })
    setApplied(world)
    onFandom?.(world)
  }

  function update(next: { genres?: string[]; picked?: string[]; own?: string }) {
    const g = next.genres ?? genres
    const t = next.picked ?? picked
    const o = next.own ?? own
    setGenres(g)
    setPicked(t)
    setOwn(o)
    onChange(compose(g, t, o))
  }

  const chip = (on: boolean) =>
    `rounded-full border px-3 py-1 text-xs ${on ? 'border-indigo-600 bg-indigo-600 text-white' : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50'}`

  return (
    <div className="space-y-4 rounded-xl border border-slate-200 bg-white p-4">
      <div>
        <p className="mb-2 text-sm font-medium text-slate-700">Genres (pick any; the first one leads)</p>
        <div className="space-y-3">
          {genreGroups.map((g) => (
            <div key={g.name}>
              <p className="mb-1 text-xs uppercase tracking-wide text-slate-500">{g.name}</p>
              {g.name === 'Fan fiction' && (
                <p className="mb-2 text-xs text-amber-700">
                  Stories set in someone else's world. Monetised YouTube videos using a franchise's characters or names can get
                  copyright claims, and the image model may soften famous characters. Original characters in the world are safest.
                </p>
              )}
              {g.name === 'Fan fiction' && applied && (
                <p className="mb-2 rounded bg-indigo-50 px-2 py-1 text-xs text-indigo-800">
                  Set up for {applied}: fitting genres, themes and narration style, plus 4 art styles that suit the world on the Style
                  tab (the closest to the source is picked). Change any of them.
                </p>
              )}
              <div className="flex flex-wrap gap-2">
                {g.items.map((item) => (
                  <button
                    key={item}
                    type="button"
                    className={chip(genres.includes(item))}
                    onClick={() => pickGenre(item)}
                  >
                    {genres.includes(item) && genres.length > 1 ? `${genres.indexOf(item) + 1}. ` : ''}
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
                onClick={() => update({ picked: toggle(picked, t) })}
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
