import { useEffect, useState } from 'react'
import { pageHelp, type HelpSection } from './helpContent'
import { GUIDE_URL } from './guide'

const find = (t?: string) => {
  if (!t) return null
  const el = document.querySelector(`[data-help="${t}"]`) ?? document.querySelector(`[data-tour="${t}"]`)
  // A heading stands for its whole section.
  return el && /^H[1-6]$/.test(el.tagName) ? (el.closest('section') ?? el) : el
}

/** The page's help in a pull-out on the right, with each section it explains numbered and highlighted on screen. */
export default function HelpDrawer({ page, onClose, onTour }: { page: string; onClose: () => void; onTour?: () => void }) {
  const help = pageHelp[page] ?? pageHelp[page.split(':')[0]]
  const [active, setActive] = useState<number | null>(null)
  const [, tick] = useState(0)

  // Re-measure markers as the page scrolls, resizes or changes.
  useEffect(() => {
    const redraw = () => tick((n) => n + 1)
    window.addEventListener('scroll', redraw, true)
    window.addEventListener('resize', redraw)
    const t = setInterval(redraw, 800)
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    window.addEventListener('keydown', onKey)
    return () => {
      window.removeEventListener('scroll', redraw, true)
      window.removeEventListener('resize', redraw)
      window.removeEventListener('keydown', onKey)
      clearInterval(t)
    }
  }, [onClose])

  const shown = (help?.sections ?? []).map((s, i) => ({ s, i, el: find(s.target) }))

  function focus(i: number, s: HelpSection) {
    setActive(i)
    find(s.target)?.scrollIntoView({ behavior: 'smooth', block: 'center' })
  }

  return (
    <>
      {/* Numbered markers and the highlighted section, on the page itself. */}
      {shown.map(({ s, i, el }) => {
        if (!el) return null
        const r = el.getBoundingClientRect()
        if (r.bottom < 0 || r.top > window.innerHeight || r.width === 0) return null
        const on = active === i
        return (
          <div key={i}>
            <div
              className={`pointer-events-none fixed z-40 rounded-xl transition-all ${on ? 'bg-indigo-400/10 ring-4 ring-indigo-500' : 'ring-2 ring-indigo-300/70'}`}
              style={{ left: r.left - 4, top: r.top - 4, width: r.width + 8, height: r.height + 8 }}
            />
            <button
              className={`fixed z-40 flex h-6 w-6 items-center justify-center rounded-full text-xs font-bold text-white shadow ${on ? 'bg-indigo-700' : 'bg-indigo-500'}`}
              style={{ left: r.left > 34 ? r.left - 32 : Math.max(2, r.left - 14), top: Math.max(2, r.left > 34 ? r.top - 2 : r.top - 14) }}
              onClick={() => setActive(i)}
              title={s.title}
            >
              {i + 1}
            </button>
          </div>
        )
      })}

      <aside className="fixed right-0 top-0 z-50 flex h-full w-[380px] max-w-[90vw] flex-col border-l border-slate-200 bg-white shadow-2xl animate-[slidein_.2s_ease-out]">
        <div className="flex items-center justify-between border-b border-slate-200 px-5 py-3">
          <div>
            <p className="text-xs font-medium uppercase tracking-wide text-indigo-600">Help</p>
            <h2 className="text-lg font-semibold">{help?.title ?? 'This page'}</h2>
          </div>
          <button className="rounded px-2 py-1 text-slate-500 hover:bg-slate-100" onClick={onClose} title="Close (Esc)">
            ✕
          </button>
        </div>
        <div className="flex-1 overflow-y-auto px-5 py-4 text-sm">
          {help ? (
            <>
              <p className="mb-4 text-slate-700">{help.intro}</p>
              <ol className="space-y-2">
                {shown.map(({ s, i, el }) => (
                  <li key={i}>
                    <button
                      className={`w-full rounded-lg border p-3 text-left ${active === i ? 'border-indigo-400 bg-indigo-50' : 'border-slate-200 hover:border-indigo-300'}`}
                      onMouseEnter={() => setActive(i)}
                      onClick={() => focus(i, s)}
                    >
                      <span className="flex items-center gap-2 font-medium">
                        <span className={`flex h-5 w-5 shrink-0 items-center justify-center rounded-full text-[11px] font-bold text-white ${el ? 'bg-indigo-500' : 'bg-slate-300'}`}>
                          {i + 1}
                        </span>
                        {s.title}
                      </span>
                      <span className="mt-1 block text-slate-600">{s.body}</span>
                      {!el && <span className="mt-1 block text-xs text-slate-400">Not on screen right now.</span>}
                    </button>
                  </li>
                ))}
              </ol>
              {help.tips && help.tips.length > 0 && (
                <div className="mt-4 rounded-lg bg-amber-50 p-3 text-amber-900">
                  <p className="mb-1 font-medium">Tips</p>
                  <ul className="list-disc space-y-1 pl-4">
                    {help.tips.map((t) => (
                      <li key={t}>{t}</li>
                    ))}
                  </ul>
                </div>
              )}
            </>
          ) : (
            <p className="text-slate-600">There is no help for this page yet.</p>
          )}
        </div>
        <div className="flex flex-wrap gap-3 border-t border-slate-200 px-5 py-3 text-sm">
          {onTour && (
            <button className="text-indigo-700 hover:underline" onClick={onTour}>
              Guided tour
            </button>
          )}
          <a className="text-indigo-700 hover:underline" href={GUIDE_URL} target="_blank" rel="noreferrer">
            Full user guide ↗
          </a>
        </div>
      </aside>
    </>
  )
}
