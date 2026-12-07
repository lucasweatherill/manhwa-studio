import { useEffect, useRef, useState, type ButtonHTMLAttributes, type ReactNode } from 'react'

type Variant = 'primary' | 'secondary' | 'ghost'
const styles: Record<Variant, string> = {
  primary: 'bg-indigo-600 text-white hover:bg-indigo-700',
  secondary: 'border border-slate-300 bg-white text-slate-800 hover:bg-slate-50',
  ghost: 'text-indigo-700 hover:underline',
}

export function Button({
  variant = 'secondary',
  busy,
  children,
  className = '',
  ...rest
}: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: Variant; busy?: boolean }) {
  return (
    <button
      {...rest}
      disabled={rest.disabled || busy}
      className={`rounded-lg px-3 py-2 text-sm font-medium disabled:cursor-not-allowed disabled:opacity-40 ${styles[variant]} ${className}`}
    >
      {busy ? 'Working...' : children}
    </button>
  )
}

export function Field({ label, hint, help, children }: { label: string; hint?: string; help?: string; children: ReactNode }) {
  return (
    <label className="block text-sm" data-help={help}>
      <span className="mb-1 block font-medium text-slate-700">{label}</span>
      {children}
      {hint && <span className="mt-1 block text-xs text-slate-500">{hint}</span>}
    </label>
  )
}

export const inputClass = 'w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm'

const OTHER = '__other__'

/**
 * A dropdown that always shows every option, plus "Other..." for a custom value.
 * With `multi`, it is a free text field and each option is a chip that adds (or removes) that word.
 */
export function Combo({
  value,
  options,
  onChange,
  multi,
}: {
  value: string
  options: string[]
  onChange: (v: string) => void
  listId?: string
  multi?: boolean
}) {
  const [custom, setCustom] = useState(false)

  if (multi) {
    const parts = value.split(',').map((s) => s.trim()).filter(Boolean)
    const toggle = (o: string) =>
      onChange((parts.includes(o) ? parts.filter((p) => p !== o) : [...parts, o]).join(', '))
    return (
      <div className="space-y-2">
        <input className={inputClass} value={value} onChange={(e) => onChange(e.target.value)} />
        <div className="flex flex-wrap gap-1.5">
          {options.map((o) => {
            const on = parts.includes(o)
            return (
              <button
                key={o}
                type="button"
                onClick={() => toggle(o)}
                className={`rounded-full border px-2.5 py-0.5 text-xs ${on ? 'border-indigo-600 bg-indigo-600 text-white' : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50'}`}
              >
                {on ? '✓ ' : '+ '}
                {o}
              </button>
            )
          })}
        </div>
      </div>
    )
  }

  const known = options.includes(value)
  const showInput = custom || (!known && value !== '')
  return (
    <div className="space-y-2">
      <select
        className={inputClass}
        value={showInput ? OTHER : value}
        onChange={(e) => {
          if (e.target.value === OTHER) {
            setCustom(true)
            onChange('')
          } else {
            setCustom(false)
            onChange(e.target.value)
          }
        }}
      >
        {!known && !showInput && <option value="">Choose...</option>}
        {options.map((o) => (
          <option key={o} value={o}>
            {o}
          </option>
        ))}
        <option value={OTHER}>Other (type your own)...</option>
      </select>
      {showInput && (
        <input
          className={inputClass}
          autoFocus={custom}
          placeholder="Type your own"
          value={value}
          onChange={(e) => onChange(e.target.value)}
        />
      )}
    </div>
  )
}

export function ErrorBox({ message, onClose }: { message: string; onClose?: () => void }) {
  return (
    <div className="mb-4 flex items-start justify-between gap-4 rounded-lg bg-red-50 p-3 text-sm text-red-800">
      <span>{message}</span>
      {onClose && (
        <button className="font-medium" onClick={onClose}>
          Dismiss
        </button>
      )}
    </div>
  )
}

export const usd = (n: number) => `$${n.toFixed(n < 1 ? 4 : 2)}`

export type SaveState = 'saved' | 'pending' | 'saving' | 'error'

/**
 * Saves `value` shortly after it stops changing, and straight away when the component closes
 * (e.g. switching tabs), so typed text is never lost.
 */
export function useAutosave<T>(value: T, save: (v: T) => Promise<unknown>, enabled = true, delay = 800): SaveState {
  const [state, setState] = useState<SaveState>('saved')
  const latest = useRef(value)
  const saved = useRef(JSON.stringify(value))
  const saveRef = useRef(save)
  saveRef.current = save
  latest.current = value

  const flush = useRef(async () => {
    const json = JSON.stringify(latest.current)
    if (json === saved.current) return
    saved.current = json
    setState('saving')
    try {
      await saveRef.current(latest.current)
      setState(JSON.stringify(latest.current) === json ? 'saved' : 'pending')
    } catch {
      saved.current = ''
      setState('error')
    }
  })

  useEffect(() => {
    if (!enabled || JSON.stringify(value) === saved.current) return
    setState('pending')
    const t = setTimeout(() => void flush.current(), delay)
    return () => clearTimeout(t)
  }, [value, enabled, delay])

  useEffect(() => {
    const f = flush.current
    return () => void f()
  }, [])

  return state
}

export function SaveBadge({ state }: { state: SaveState }) {
  const text = { saved: 'All changes saved', pending: 'Unsaved changes...', saving: 'Saving...', error: 'Could not save. Will retry on next change.' }[state]
  return <span className={`text-xs ${state === 'error' ? 'text-red-600' : 'text-slate-500'}`}>{text}</span>
}

/** Burn captions into videos (a project setting). SRT files for YouTube are always available. */
export function CaptionToggle({ burn, onChange }: { burn: boolean; onChange: (burn: boolean) => void }) {
  return (
    <label className="flex items-start gap-2 text-sm">
      <input type="checkbox" className="mt-1" checked={burn} onChange={(e) => onChange(e.target.checked)} />
      <span>
        Burn captions into the video
        <span className="block text-xs text-slate-500">
          Bold white words at the bottom, always visible, for people watching with the sound off. Either way you get an SRT
          file to upload to YouTube as subtitles, which viewers can turn on or off. Takes effect on the next build or rebuild.
        </span>
      </span>
    </label>
  )
}
