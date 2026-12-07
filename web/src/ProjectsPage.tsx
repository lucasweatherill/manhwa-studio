import { useEffect, useState } from 'react'
import { projects, type Project, type ProjectSummary } from './api'
import { projectProgress } from './progress'
import { Button, ErrorBox, inputClass, usd } from './ui'

const cardButton =
  'rounded-md border border-slate-200 bg-white px-2 py-1 text-xs text-slate-600 hover:border-indigo-400 hover:text-indigo-700'

/** The season a sequel of this story would be, from a title ending in "Season N" (the server decides for sure). */
const nextSeason = (title: string) => Number(/season\s+(\d+)\s*$/i.exec(title)?.[1] ?? 1) + 1

export default function ProjectsPage() {
  const [list, setList] = useState<ProjectSummary[] | null>(null)
  const [title, setTitle] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  // The list endpoint returns summaries; each story is loaded in full for its progress line.
  const [full, setFull] = useState<Record<string, Project>>({})

  useEffect(() => {
    projects
      .list()
      .then((l) => {
        setList(l)
        for (const p of l)
          projects.get(p.id).then((x) => setFull((f) => ({ ...f, [p.id]: x }))).catch(() => {})
      })
      .catch((e: Error) => setError(e.message))
  }, [])

  async function create(e: React.FormEvent) {
    e.preventDefault()
    setBusy(true)
    try {
      const p = await projects.create(title)
      window.location.hash = `#/p/${p.id}/story`
    } catch (err) {
      setError((err as Error).message)
      setBusy(false)
    }
  }

  return (
    <section>
      <h2 className="mb-4 text-xl font-semibold">Stories</h2>
      {error && <ErrorBox message={error} />}
      <form onSubmit={create} className="mb-6 flex gap-2" data-tour="new-story">
        <input
          className={`${inputClass} max-w-md`}
          placeholder="Working title for a new story"
          value={title}
          onChange={(e) => setTitle(e.target.value)}
        />
        <Button variant="primary" busy={busy}>
          New story
        </Button>
      </form>
      {list && list.length === 0 && <p className="text-slate-500">No stories yet. Start one above.</p>}
      <ul className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3" data-tour="story-list">
        {list?.map((p) => (
          <li key={p.id} className="relative">
            <div className="absolute right-3 top-3 flex gap-1">
              <button
                type="button"
                className={cardButton}
                title="Start a new story that continues this one: same settings, styles and characters (in their latest look), with a recap and the story's facts"
                onClick={async () => {
                  try {
                    const sequel = await projects.startSequel(p.id)
                    window.location.hash = `#/p/${sequel.id}/story`
                  } catch (err) {
                    setError((err as Error).message)
                  }
                }}
              >
                Start season {nextSeason(p.title)}
              </button>
              <button
                type="button"
                className={cardButton}
                title="Copy this story's settings, styles and characters (with their pictures) into a new story"
                onClick={async () => {
                  try {
                    const copy = await projects.duplicate(p.id)
                    window.location.hash = `#/p/${copy.id}/story`
                  } catch (err) {
                    setError((err as Error).message)
                  }
                }}
              >
                Duplicate
              </button>
              <button
                type="button"
                className={`${cardButton} hover:!border-red-400 hover:!text-red-700`}
                title="Delete this story"
                onClick={async () => {
                  if (!confirm(`Delete "${p.title}"? Its settings, pictures, audio and videos are removed from the app.`)) return
                  try {
                    await projects.remove(p.id)
                    setList((l) => l?.filter((x) => x.id !== p.id) ?? l)
                  } catch (err) {
                    setError((err as Error).message)
                  }
                }}
              >
                Delete
              </button>
            </div>
            <a
              href={`#/p/${p.id}/story`}
              className="block rounded-xl border border-slate-200 bg-white p-4 hover:border-indigo-400"
            >
              <div className="pr-64 font-semibold">{p.title}</div>
              <div className="text-sm text-slate-600">{p.genre}</div>
              {full[p.id] && (
                <div className="mt-2 text-xs font-medium text-indigo-700">{projectProgress(full[p.id]).line}</div>
              )}
              <div className="mt-1 text-xs text-slate-500">
                {p.characters} characters · spent {usd(p.spentUsd)} · {new Date(p.updatedAt).toLocaleString()}
              </div>
            </a>
          </li>
        ))}
      </ul>
    </section>
  )
}
