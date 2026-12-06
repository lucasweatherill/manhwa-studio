import { useEffect, useState } from 'react'
import { projects, type ProjectSummary } from './api'
import { Button, ErrorBox, inputClass, usd } from './ui'

export default function ProjectsPage() {
  const [list, setList] = useState<ProjectSummary[] | null>(null)
  const [title, setTitle] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    projects.list().then(setList).catch((e: Error) => setError(e.message))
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
      <form onSubmit={create} className="mb-6 flex gap-2">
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
      <ul className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        {list?.map((p) => (
          <li key={p.id}>
            <a
              href={`#/p/${p.id}/story`}
              className="block rounded-xl border border-slate-200 bg-white p-4 hover:border-indigo-400"
            >
              <div className="font-semibold">{p.title}</div>
              <div className="text-sm text-slate-600">{p.genre}</div>
              <div className="mt-2 text-xs text-slate-500">
                {p.characters} characters · spent {usd(p.spentUsd)} · {new Date(p.updatedAt).toLocaleString()}
              </div>
            </a>
          </li>
        ))}
      </ul>
    </section>
  )
}
