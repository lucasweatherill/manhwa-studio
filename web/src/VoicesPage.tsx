import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { api, ApiError, type VoiceList } from './api'

export default function VoicesPage() {
  const [list, setList] = useState<VoiceList | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState<string | null>(null)
  const [playing, setPlaying] = useState<string | null>(null)
  const [filter, setFilter] = useState('')
  const [batchLimit, setBatchLimit] = useState(12)
  const [newVoice, setNewVoice] = useState({ idOrLink: '', name: '' })
  const [batch, setBatch] = useState<{ done: number; total: number } | null>(null)
  const audio = useRef<HTMLAudioElement | null>(null)
  const stopBatch = useRef(false)

  const load = useCallback(async (refresh = false) => {
    setError(null)
    try {
      setList(await api.voices(refresh))
    } catch (e) {
      setError((e as Error).message)
    }
  }, [])

  useEffect(() => {
    load()
    return () => audio.current?.pause()
  }, [load])

  const shown = useMemo(() => {
    const q = filter.trim().toLowerCase()
    return (list?.voices ?? []).filter(
      (v) => !q || [v.id, v.name, v.details].some((t) => t?.toLowerCase().includes(q)),
    )
  }, [list, filter])

  const missing = shown.filter((v) => !v.hasSample)

  function play(voiceId: string) {
    audio.current?.pause()
    if (playing === voiceId) {
      setPlaying(null)
      return
    }
    const a = new Audio(api.sampleUrl(voiceId))
    a.onended = () => setPlaying(null)
    a.play().catch((e: Error) => setError(`Could not play sample: ${e.message}`))
    audio.current = a
    setPlaying(voiceId)
  }

  function markRecorded(voiceId: string) {
    setList((l) => l && { ...l, voices: l.voices.map((v) => (v.id === voiceId ? { ...v, hasSample: true } : v)) })
  }

  async function record(voiceId: string, thenPlay: boolean) {
    setBusy(voiceId)
    setError(null)
    try {
      await api.recordSample(voiceId)
      markRecorded(voiceId)
      if (thenPlay) play(voiceId)
      return true
    } catch (e) {
      setError((e as Error).message)
      return !(e instanceof ApiError && e.status === 429)
    } finally {
      setBusy(null)
    }
  }

  async function recordMissing() {
    const todo = missing.slice(0, batchLimit)
    stopBatch.current = false
    setBatch({ done: 0, total: todo.length })
    for (let i = 0; i < todo.length && !stopBatch.current; i++) {
      const ok = await record(todo[i].id, false)
      setBatch({ done: i + 1, total: todo.length })
      if (!ok) break
    }
    setBatch(null)
  }

  async function addVoice(e: React.FormEvent) {
    e.preventDefault()
    setError(null)
    try {
      await api.addVoice(newVoice.idOrLink, newVoice.name)
      setNewVoice({ idOrLink: '', name: '' })
      await load()
    } catch (err) {
      setError((err as Error).message)
    }
  }

  async function choose(voiceId: string) {
    try {
      const s = await api.chooseVoice(voiceId)
      setList((l) => l && { ...l, selected: s.voice })
    } catch (e) {
      setError((e as Error).message)
    }
  }

  if (!list) {
    return error ? <ErrorBox message={error} /> : <p className="text-slate-500">Loading voices...</p>
  }

  return (
    <section data-help="voices-list">
      <div className="mb-6">
        <h2 className="text-xl font-semibold">Narrator voice</h2>
        <p className="mt-1 text-sm text-slate-600">
          {list.voices.length} voices for <code className="rounded bg-slate-200 px-1">{list.model}</code>. Each sample is
          recorded once, stored, and replayed for free after that.
        </p>
        <p className="mt-2 text-sm italic text-slate-500">Sample line: "{list.sampleText}"</p>
      </div>

      <div className="mb-4 flex flex-wrap items-center gap-3" data-help="voices-tools">
        <input
          className="w-64 rounded-lg border border-slate-300 px-3 py-2 text-sm"
          placeholder="Filter by name, language, gender..."
          value={filter}
          onChange={(e) => setFilter(e.target.value)}
        />
        {batch ? (
          <button
            className="rounded-lg bg-slate-200 px-3 py-2 text-sm font-medium"
            onClick={() => (stopBatch.current = true)}
          >
            Recording {batch.done} of {batch.total}... Stop
          </button>
        ) : (
          <span className="flex items-center gap-2 text-sm">
            <button
              className="rounded-lg bg-indigo-600 px-3 py-2 font-medium text-white disabled:opacity-40"
              disabled={missing.length === 0 || busy !== null}
              onClick={recordMissing}
            >
              Record missing samples
            </button>
            up to
            <input
              type="number"
              min={1}
              max={50}
              className="w-16 rounded-lg border border-slate-300 px-2 py-2"
              value={batchLimit}
              onChange={(e) => setBatchLimit(Math.max(1, Number(e.target.value) || 1))}
            />
            <span className="text-slate-500">({missing.length} not recorded)</span>
          </span>
        )}
        <button className="ml-auto text-sm text-indigo-700 hover:underline" onClick={() => load(true)}>
          Refresh voice list
        </button>
      </div>

      <p className="mb-4 text-xs text-slate-500">
        Free models allow 20 requests a minute and 50 a day until your account has bought $10 of OpenRouter credits.
      </p>

      {error && <ErrorBox message={error} />}

      <form onSubmit={addVoice} className="mb-4 flex flex-wrap items-center gap-2 rounded-xl border border-slate-200 bg-white p-4 text-sm">
        <span className="font-medium">Add a voice:</span>
        <input
          className="min-w-72 flex-1 rounded-lg border border-slate-300 px-3 py-2"
          placeholder="Paste a fish.audio voice link or id"
          value={newVoice.idOrLink}
          onChange={(e) => setNewVoice({ ...newVoice, idOrLink: e.target.value })}
        />
        <input
          className="w-40 rounded-lg border border-slate-300 px-3 py-2"
          placeholder="Name (optional)"
          value={newVoice.name}
          onChange={(e) => setNewVoice({ ...newVoice, name: e.target.value })}
        />
        <button
          className="rounded-lg border border-indigo-600 px-3 py-2 font-medium text-indigo-700 disabled:opacity-40"
          disabled={!newVoice.idOrLink.trim()}
        >
          Add
        </button>
        <a className="text-indigo-700 hover:underline" href="https://fish.audio/discovery" target="_blank" rel="noreferrer">
          Browse Fish voices
        </a>
      </form>

      <div className="overflow-hidden rounded-xl border border-slate-200 bg-white">
        <table className="w-full text-sm">
          <thead className="bg-slate-100 text-left text-slate-600">
            <tr>
              <th className="px-4 py-3">Voice</th>
              <th className="px-4 py-3">Details</th>
              <th className="px-4 py-3">Sample</th>
              <th className="px-4 py-3"></th>
            </tr>
          </thead>
          <tbody>
            {shown.map((v) => {
              const selected = list.selected === v.id || (!list.selected && v.id === '')
              return (
                <tr key={v.id} className={`border-t border-slate-100 ${selected ? 'bg-indigo-50' : ''}`}>
                  <td className="px-4 py-3">
                    <div className="font-medium">{v.name ?? v.id}</div>
                    {v.name && v.id && <div className="font-mono text-xs text-slate-500">{v.id}</div>}
                  </td>
                  <td className="px-4 py-3 text-slate-600">{v.details}</td>
                  <td className="px-4 py-3">
                    {v.hasSample ? (
                      <button
                        className="rounded-lg border border-slate-300 px-3 py-1.5 font-medium hover:bg-slate-50"
                        onClick={() => play(v.id)}
                      >
                        {playing === v.id ? 'Stop' : 'Play'}
                      </button>
                    ) : (
                      <button
                        className="rounded-lg border border-dashed border-slate-400 px-3 py-1.5 text-slate-700 hover:bg-slate-50 disabled:opacity-40"
                        disabled={busy !== null || batch !== null}
                        onClick={() => record(v.id, true)}
                      >
                        {busy === v.id ? 'Recording...' : 'Record and play'}
                      </button>
                    )}
                  </td>
                  <td className="px-4 py-3 text-right">
                    {selected ? (
                      <span className="font-semibold text-indigo-700">Narrator</span>
                    ) : (
                      <button className="text-indigo-700 hover:underline" onClick={() => choose(v.id)}>
                        Use this voice
                      </button>
                    )}
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
    </section>
  )
}

function ErrorBox({ message }: { message: string }) {
  return <p className="mb-4 rounded-lg bg-red-50 p-3 text-sm text-red-800">{message}</p>
}
