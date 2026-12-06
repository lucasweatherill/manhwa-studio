import { useCallback, useEffect, useRef, useState } from 'react'
import { projects, type Episode } from '../api'

const SPEEDS = [1, 1.25, 1.5, 2]

/**
 * Reads an episode like a webtoon: panels in one vertical strip with the narration playing panel by panel, scrolling
 * along. Click a panel to play from there. Keys: space play/pause, arrows previous/next, Esc close.
 */
export default function WebtoonReader({ id, ep, stamp, onClose }: { id: string; ep: Episode; stamp: string; onClose: () => void }) {
  const [current, setCurrent] = useState(0)
  const [playing, setPlaying] = useState(false)
  const [speed, setSpeed] = useState(1)
  const [showText, setShowText] = useState(true)
  const [follow, setFollow] = useState(true)
  const audio = useRef<HTMLAudioElement>(new Audio())
  const refs = useRef<(HTMLDivElement | null)[]>([])
  const panels = ep.panels
  const voiced = panels.some((p) => p.audioFile)

  const scrollTo = useCallback((i: number) => {
    refs.current[i]?.scrollIntoView({ behavior: 'smooth', block: 'center' })
  }, [])

  const playFrom = useCallback(
    (i: number) => {
      if (i >= panels.length) {
        setPlaying(false)
        return
      }
      setCurrent(i)
      if (follow) scrollTo(i)
      const file = panels[i].audioFile
      const a = audio.current
      if (!file) {
        // No narration for this panel: show it for a moment, then move on.
        a.pause()
        a.removeAttribute('src')
        a.dataset.wait = String(i)
        setTimeout(() => {
          if (a.dataset.wait === String(i)) playFrom(i + 1)
        }, 2000 / speed)
        return
      }
      a.dataset.wait = ''
      a.src = `${projects.file(id, file)}?v=${stamp}`
      a.playbackRate = speed
      a.play().catch(() => setPlaying(false))
      setPlaying(true)
    },
    [panels, id, stamp, speed, follow, scrollTo],
  )

  // The next panel plays when one ends.
  useEffect(() => {
    const a = audio.current
    const onEnded = () => playFrom(current + 1)
    a.addEventListener('ended', onEnded)
    return () => a.removeEventListener('ended', onEnded)
  }, [current, playFrom])

  useEffect(() => {
    audio.current.playbackRate = speed
  }, [speed])

  useEffect(() => {
    const a = audio.current
    document.body.style.overflow = 'hidden'
    return () => {
      a.pause()
      a.dataset.wait = ''
      document.body.style.overflow = ''
    }
  }, [])

  const toggle = useCallback(() => {
    const a = audio.current
    if (playing) {
      a.pause()
      a.dataset.wait = ''
      setPlaying(false)
    } else if (a.src && !a.ended && a.currentTime > 0) {
      a.play()
      setPlaying(true)
    } else {
      playFrom(current)
    }
  }, [playing, current, playFrom])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose()
      else if (e.key === ' ') {
        e.preventDefault()
        toggle()
      } else if (e.key === 'ArrowDown' || e.key === 'ArrowRight') {
        e.preventDefault()
        const n = Math.min(panels.length - 1, current + 1)
        playing ? playFrom(n) : (setCurrent(n), scrollTo(n))
      } else if (e.key === 'ArrowUp' || e.key === 'ArrowLeft') {
        e.preventDefault()
        const n = Math.max(0, current - 1)
        playing ? playFrom(n) : (setCurrent(n), scrollTo(n))
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [toggle, onClose, current, playing, panels.length, playFrom, scrollTo])

  const title = ep.title ?? (ep.mode === 'part' ? `Part ${ep.part}` : 'Episode')

  return (
    <div className="fixed inset-0 z-50 flex flex-col bg-neutral-900 text-white">
      <div className="flex flex-wrap items-center gap-3 border-b border-neutral-700 bg-neutral-950 px-4 py-2 text-sm">
        <span className="font-semibold">{title}</span>
        <span className="text-neutral-400">
          Panel {current + 1} of {panels.length}
        </span>
        {voiced && (
          <button className="rounded bg-indigo-600 px-3 py-1 font-medium hover:bg-indigo-500" onClick={toggle}>
            {playing ? 'Pause' : 'Play'}
          </button>
        )}
        {voiced && (
          <select
            className="rounded bg-neutral-800 px-2 py-1"
            value={speed}
            onChange={(e) => setSpeed(Number(e.target.value))}
            title="Narration speed"
          >
            {SPEEDS.map((s) => (
              <option key={s} value={s}>
                {s}×
              </option>
            ))}
          </select>
        )}
        <label className="flex items-center gap-1">
          <input type="checkbox" checked={showText} onChange={(e) => setShowText(e.target.checked)} /> Text
        </label>
        {voiced && (
          <label className="flex items-center gap-1" title="Scroll to each panel as it plays">
            <input type="checkbox" checked={follow} onChange={(e) => setFollow(e.target.checked)} /> Follow
          </label>
        )}
        <span className="hidden text-xs text-neutral-500 md:inline">Space play · ↑↓ panels · click a panel to play from it</span>
        <button className="ml-auto rounded px-3 py-1 hover:bg-neutral-800" onClick={onClose}>
          Close ✕
        </button>
      </div>
      <div className="flex-1 overflow-y-auto">
        <div className="mx-auto max-w-[720px] pb-[40vh]">
          {panels.map((p, i) => (
            <div
              key={i}
              ref={(el) => {
                refs.current[i] = el
              }}
              className={`relative cursor-pointer ${i === current ? 'outline outline-2 -outline-offset-2 outline-indigo-400' : ''}`}
              onClick={() => (voiced ? playFrom(i) : setCurrent(i))}
            >
              {p.imageFile ? (
                <img src={`${projects.file(id, p.imageFile)}?v=${stamp}`} alt={`Panel ${i + 1}`} className="block w-full" loading="lazy" />
              ) : (
                <div className="flex aspect-[4/3] items-center justify-center bg-neutral-800 px-8 text-center text-lg text-neutral-300">
                  {p.narration}
                </div>
              )}
              {showText && p.imageFile && (
                <p className={`px-5 py-3 text-[15px] leading-relaxed ${i === current ? 'bg-neutral-800 text-white' : 'text-neutral-300'}`}>
                  {p.narration}
                </p>
              )}
            </div>
          ))}
          <p className="py-10 text-center text-neutral-500">End of {title}</p>
        </div>
      </div>
    </div>
  )
}
