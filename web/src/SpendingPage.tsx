import { useCallback, useEffect, useState } from 'react'
import { spending, type Spending, type SpendRow } from './api'
import { Button, ErrorBox, inputClass, usd } from './ui'

const KIND_LABEL: Record<string, string> = {
  writing: 'Writing and planning',
  images: 'Pictures',
  voice: 'Voice',
  vision: 'Character checks',
}

const money = (s: string): number | null => {
  const t = s.trim().replace(/^\$/, '')
  if (!t) return null
  const n = Number(t)
  return Number.isFinite(n) && n >= 0 ? n : NaN
}

export default function SpendingPage() {
  const [data, setData] = useState<Spending | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [cap, setCap] = useState('')
  const [ask, setAsk] = useState('')
  const [budgets, setBudgets] = useState<Record<string, string>>({})
  const [saved, setSaved] = useState<string | null>(null)

  const load = useCallback(async () => {
    try {
      const d = await spending.get()
      setData(d)
      setCap(d.dailyCapUsd?.toString() ?? '')
      setAsk(d.confirmAboveUsd?.toString() ?? '')
      setBudgets(Object.fromEntries(d.stories.map((s) => [s.id, s.budgetUsd?.toString() ?? ''])))
    } catch (e) {
      setError((e as Error).message)
    }
  }, [])

  useEffect(() => {
    load()
  }, [load])

  async function saveLimits() {
    const c = money(cap)
    const a = money(ask)
    if (Number.isNaN(c) || Number.isNaN(a)) return setError('Amounts must be dollar numbers, like 5 or 2.50.')
    try {
      await spending.saveSettings(c, a)
      setSaved('limits')
      await load()
    } catch (e) {
      setError((e as Error).message)
    }
  }

  async function saveBudget(id: string) {
    const b = money(budgets[id] ?? '')
    if (Number.isNaN(b)) return setError('A budget must be a dollar number, like 10.')
    try {
      await spending.setBudget(id, b)
      setSaved(id)
      await load()
    } catch (e) {
      setError((e as Error).message)
    }
  }

  if (!data) return error ? <ErrorBox message={error} /> : <p className="text-slate-500">Loading...</p>

  const maxDay = Math.max(0.01, ...data.days.map((d) => d.cost))
  const capPct = data.dailyCapUsd ? Math.min(100, (data.today / data.dailyCapUsd) * 100) : null

  return (
    <div className="space-y-6">
      {error && <ErrorBox message={error} onClose={() => setError(null)} />}

      <section className="grid gap-4 sm:grid-cols-3" data-help="spend-stats">
        <Stat label="Today" value={usd(data.today)} note={data.dailyCapUsd != null ? `of ${usd(data.dailyCapUsd)} cap` : 'no cap set'} />
        <Stat label="Last 7 days" value={usd(data.week)} />
        <Stat label="All stories" value={usd(data.stories.reduce((t, s) => t + s.spent, 0))} note="since each story began" />
      </section>

      {capPct != null && (
        <div>
          <div className="h-2 overflow-hidden rounded-full bg-slate-200">
            <div
              className={`h-full ${capPct >= 100 ? 'bg-red-500' : capPct >= 80 ? 'bg-amber-500' : 'bg-indigo-500'}`}
              style={{ width: `${capPct}%` }}
            />
          </div>
          {capPct >= 100 && (
            <p className="mt-1 text-sm text-red-700">
              Today's cap is reached. Paid models are paused until tomorrow; free models still work.
            </p>
          )}
        </div>
      )}

      <section className="rounded-xl border border-slate-200 bg-white p-5">
        <h2 className="mb-1 text-lg font-semibold" data-help="spend-limits">Limits</h2>
        <p className="mb-4 text-sm text-slate-600">
          The cap stops paid calls for the rest of the day once reached; a job that hits it stops and keeps what it made.
          Free models are never blocked. Leave a box empty for no limit.
        </p>
        <div className="flex flex-wrap items-end gap-4">
          <label className="text-sm">
            <span className="mb-1 block font-medium">Daily cap ($)</span>
            <input className={inputClass + ' w-32'} value={cap} placeholder="none" onChange={(e) => setCap(e.target.value)} />
          </label>
          <label className="text-sm">
            <span className="mb-1 block font-medium">Ask before anything over ($)</span>
            <input className={inputClass + ' w-32'} value={ask} placeholder="never ask" onChange={(e) => setAsk(e.target.value)} />
          </label>
          <Button variant="primary" onClick={saveLimits}>
            Save limits
          </Button>
          {saved === 'limits' && <span className="text-sm text-green-700">Saved</span>}
        </div>
      </section>

      <section className="rounded-xl border border-slate-200 bg-white p-5">
        <h2 className="mb-3 text-lg font-semibold" data-help="spend-chart">Last 14 days</h2>
        <div className="flex h-32 items-end gap-1">
          {data.days.map((d) => (
            <div key={d.day} className="flex flex-1 flex-col items-center gap-1" title={`${d.day}: ${usd(d.cost)}`}>
              <div className="w-full rounded-t bg-indigo-500" style={{ height: `${(d.cost / maxDay) * 100}%`, minHeight: d.cost > 0 ? 2 : 0 }} />
              <span className="text-[10px] text-slate-500">{d.day.slice(8)}</span>
            </div>
          ))}
        </div>
      </section>

      <div className="grid gap-6 md:grid-cols-2" data-help="spend-breakdown">
        <Breakdown title="By kind of work" rows={data.byKind} label={(n) => KIND_LABEL[n] ?? n} />
        <Breakdown title="By model" rows={data.byModel} label={(n) => n} />
      </div>

      <section className="rounded-xl border border-slate-200 bg-white p-5">
        <h2 className="mb-1 text-lg font-semibold" data-help="spend-stories">By story</h2>
        <p className="mb-3 text-sm text-slate-600">
          A budget stops paid calls for that story once its total reaches it. The kinds split only covers spending since
          this page was added.
        </p>
        <table className="w-full text-sm">
          <thead className="text-left text-slate-500">
            <tr>
              <th className="py-1">Story</th>
              <th className="py-1 text-right">Today</th>
              <th className="py-1 text-right">Total</th>
              <th className="py-1 pl-6">Split</th>
              <th className="py-1 pl-4">Budget ($)</th>
            </tr>
          </thead>
          <tbody>
            {data.stories.map((s) => {
              const over = s.budgetUsd != null && s.spent >= s.budgetUsd
              return (
                <tr key={s.id} className="border-t border-slate-100 align-middle">
                  <td className="py-2">
                    <a className="font-medium text-indigo-700 hover:underline" href={`#/p/${s.id}`}>
                      {s.title}
                    </a>
                  </td>
                  <td className="py-2 text-right">{usd(s.today)}</td>
                  <td className={`py-2 text-right ${over ? 'font-semibold text-red-700' : ''}`}>{usd(s.spent)}</td>
                  <td className="py-2 pl-6 text-xs text-slate-500">
                    {Object.entries(s.byKind)
                      .filter(([, c]) => c > 0)
                      .map(([k, c]) => `${KIND_LABEL[k] ?? k} ${usd(c)}`)
                      .join(' · ')}
                  </td>
                  <td className="py-2 pl-4">
                    <div className="flex items-center gap-2">
                      <input
                        className={inputClass + ' w-24'}
                        value={budgets[s.id] ?? ''}
                        placeholder="none"
                        onChange={(e) => setBudgets({ ...budgets, [s.id]: e.target.value })}
                        onKeyDown={(e) => e.key === 'Enter' && saveBudget(s.id)}
                      />
                      {(budgets[s.id] ?? '') !== (s.budgetUsd?.toString() ?? '') && (
                        <Button variant="secondary" onClick={() => saveBudget(s.id)}>
                          Save
                        </Button>
                      )}
                      {saved === s.id && <span className="text-xs text-green-700">Saved</span>}
                      {over && <span className="text-xs text-red-700">Used up</span>}
                    </div>
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
        {data.other > 0 && <p className="mt-2 text-xs text-slate-500">Outside any story (voice samples and so on): {usd(data.other)}</p>}
      </section>
    </div>
  )
}

function Stat({ label, value, note }: { label: string; value: string; note?: string }) {
  return (
    <div className="rounded-xl border border-slate-200 bg-white p-4">
      <div className="text-sm text-slate-500">{label}</div>
      <div className="text-2xl font-semibold">{value}</div>
      {note && <div className="text-xs text-slate-500">{note}</div>}
    </div>
  )
}

function Breakdown({ title, rows, label }: { title: string; rows: SpendRow[]; label: (n: string) => string }) {
  const max = Math.max(0.0001, ...rows.map((r) => r.cost))
  return (
    <section className="rounded-xl border border-slate-200 bg-white p-5">
      <h2 className="mb-3 text-lg font-semibold">{title}</h2>
      {rows.length === 0 && <p className="text-sm text-slate-500">Nothing yet.</p>}
      <div className="space-y-2">
        {rows.map((r) => (
          <div key={r.name} className="text-sm">
            <div className="flex justify-between gap-2">
              <span className="truncate" title={r.name}>
                {label(r.name)}
              </span>
              <span className="shrink-0 text-slate-600">
                {usd(r.cost)} <span className="text-xs text-slate-400">({r.calls} calls)</span>
              </span>
            </div>
            <div className="mt-0.5 h-1.5 rounded-full bg-slate-100">
              <div className="h-full rounded-full bg-indigo-400" style={{ width: `${(r.cost / max) * 100}%` }} />
            </div>
          </div>
        ))}
      </div>
    </section>
  )
}
