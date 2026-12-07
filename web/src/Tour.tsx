import { useCallback, useEffect, useLayoutEffect, useState } from 'react'

export type TourStep = { target?: string; title: string; body: string }

/** The guided tours, shown once per account. Targets are [data-tour="..."] elements; missing ones show centred. */
export const tours: Record<string, TourStep[]> = {
  home: [
    {
      title: 'Welcome to Manhwa Studio',
      body: 'This app turns a story idea into a narrated manhwa recap video for YouTube: you write the idea, pick an art style and characters, plan the story, and the app writes, draws, voices and edits it. This quick tour shows the key places. It takes a minute.',
    },
    { target: 'new-story', title: 'Start a story here', body: 'Type a working title and click New story. You can rename it later. Each story keeps its own settings, characters, plan, parts and spend.' },
    { target: 'story-list', title: 'Your stories', body: 'Every story you make shows here with its progress and what it has cost. Only you can see your stories. Duplicate one to try a variation, or start Season 2 from a finished one.' },
    { target: 'nav-voices', title: 'Pick the narrator', body: 'Listen to the voices and choose the narrator. The default voice model is free (about 50 recordings a day), so test runs cost almost nothing for voice.' },
    { target: 'nav-spending', title: 'Keep spending under control', body: 'Pictures and writing cost money (typically a few cents per test episode). Set a daily cap, an "ask me first" amount and per-story budgets here. Every button that costs money shows an estimate first.' },
    { target: 'nav-alerts', title: 'Get told when it is done', body: 'Making a full part takes a few minutes. Turn on a sound or desktop notification, and a strip at the top shows progress and time left for everything running.' },
    { target: 'nav-help', title: 'Help is always here', body: 'Click Help on any page for a pull-out that explains each part of that page, with the full user guide and these tours one click away. Now create your first story: the story page will show you the steps.' },
  ],
  project: [
    { target: 'tabs', title: 'Seven steps, left to right', body: 'Story, Art style, Characters, Voice, Plan, Episode, Final video. A tick shows a step is done. You can go back to any step at any time.' },
    { target: 'whats-next', title: 'Always know the next step', body: 'This bar shows where you are and has one button for the next thing to do. Follow it and you will not get lost.' },
    { target: 'tab-story', title: '1. Story', body: 'Pick genres and themes (fan fiction worlds set fitting defaults for you), write a one-paragraph premise, and choose a narration style and length. YouTube-safe content is on by default.' },
    { target: 'tab-style', title: '2. Art style', body: 'Get 4 style suggestions, draw cheap samples of the same scene, and pick one. Every panel uses it, so the look stays consistent.' },
    { target: 'tab-characters', title: '3. Characters', body: 'Describe up to 6 main characters, draw and approve their portraits, add outfits and later looks. Approved portraits keep faces consistent. You can also set name pronunciations and character voices here.' },
    { target: 'tab-plan', title: '5. Plan', body: 'Opus drafts the whole story arc as parts. Edit it, ask the editor for notes, lock parts you like, then make parts one at a time or all in a queue.' },
    { target: 'tab-episode', title: '6. Episode: test first', body: 'Make a short test episode (6 panels, a few cents) before anything big. Check the pictures, voice and pacing; fix single panels without remaking everything.' },
    { target: 'tab-final', title: '7. Final video', body: 'Join the finished parts into one upload with chapters, captions, a title, description, tags and a thumbnail drafted for you.' },
    { target: 'spent', title: 'What this story has cost', body: 'The running total for this story. Set a budget and the app stops paid calls when it is reached.' },
  ],
}

export function Tour({ steps, onClose }: { steps: TourStep[]; onClose: () => void }) {
  const [i, setI] = useState(0)
  const [rect, setRect] = useState<DOMRect | null>(null)
  const step = steps[i]

  const measure = useCallback(() => {
    const el = step.target ? document.querySelector(`[data-tour="${step.target}"]`) : null
    setRect(el ? el.getBoundingClientRect() : null)
  }, [step])

  useLayoutEffect(() => {
    const el = step.target ? document.querySelector(`[data-tour="${step.target}"]`) : null
    el?.scrollIntoView({ block: 'center', behavior: 'instant' as ScrollBehavior })
    measure()
  }, [step, measure])

  useEffect(() => {
    window.addEventListener('resize', measure)
    window.addEventListener('scroll', measure, true)
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose()
      if (e.key === 'ArrowRight' || e.key === 'Enter') next()
      if (e.key === 'ArrowLeft') setI((n) => Math.max(0, n - 1))
    }
    window.addEventListener('keydown', onKey)
    return () => {
      window.removeEventListener('resize', measure)
      window.removeEventListener('scroll', measure, true)
      window.removeEventListener('keydown', onKey)
    }
  })

  function next() {
    if (i + 1 >= steps.length) onClose()
    else setI(i + 1)
  }

  const pad = 6
  const card = 340
  let pos: React.CSSProperties = { left: '50%', top: '50%', transform: 'translate(-50%, -50%)' }
  if (rect) {
    const below = rect.bottom + 12 + 200 < window.innerHeight
    const left = Math.min(Math.max(12, rect.left + rect.width / 2 - card / 2), window.innerWidth - card - 12)
    pos = below ? { left, top: rect.bottom + pad + 10 } : { left, top: Math.max(12, rect.top - pad - 10), transform: 'translateY(-100%)' }
  }

  return (
    <div className="fixed inset-0 z-[60]" role="dialog" aria-label={step.title}>
      {rect ? (
        <div
          className="pointer-events-none fixed rounded-xl ring-4 ring-indigo-400 transition-all"
          style={{
            left: rect.left - pad,
            top: rect.top - pad,
            width: rect.width + pad * 2,
            height: rect.height + pad * 2,
            boxShadow: '0 0 0 9999px rgba(15, 23, 42, 0.55)',
          }}
        />
      ) : (
        <div className="fixed inset-0 bg-slate-900/55" />
      )}
      <div className="fixed rounded-xl bg-white p-5 shadow-2xl" style={{ ...pos, width: card }}>
        <p className="mb-1 text-xs font-medium uppercase tracking-wide text-indigo-600">
          {i + 1} of {steps.length}
        </p>
        <h3 className="mb-2 text-lg font-semibold">{step.title}</h3>
        <p className="mb-4 text-sm leading-relaxed text-slate-700">{step.body}</p>
        <div className="flex items-center justify-between">
          <button className="text-sm text-slate-500 hover:text-slate-800" onClick={onClose}>
            Skip tour
          </button>
          <div className="flex gap-2">
            {i > 0 && (
              <button className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm" onClick={() => setI(i - 1)}>
                Back
              </button>
            )}
            <button className="rounded-lg bg-indigo-600 px-3 py-1.5 text-sm font-medium text-white hover:bg-indigo-500" onClick={next}>
              {i + 1 >= steps.length ? 'Done' : 'Next'}
            </button>
          </div>
        </div>
      </div>
    </div>
  )
}
