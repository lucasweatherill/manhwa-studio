// Rough "time left" for running jobs: the observed speed of the current stage once it has moved, otherwise typical
// speeds, plus typical times for the stages still to come.

const PER_ITEM: [RegExp, number][] = [
  [/^Drawing panels/i, 4.5], // three at a time, ~13 s each
  [/^Recording narration/i, 4],
  [/^Rendering/i, 2.5],
  [/^Checking panels/i, 4],
  [/^Redrawing flagged/i, 16],
]

type Sample = { stage: string; n: number; t: number }
const seen = new Map<string, Sample>()

function perItem(stage: string) {
  return PER_ITEM.find(([re]) => re.test(stage))?.[1] ?? 4
}

/** Seconds left, or null when there is nothing sensible to say. */
export function eta(key: string, status: string, progress: string, panels: number, audioOnly: boolean): number | null {
  const m = /^(.*?)(\d+)\/(\d+)/.exec(progress)
  const now = Date.now()
  let current = 0
  if (m) {
    const stage = m[1].trim()
    const n = Number(m[2])
    const total = Number(m[3])
    const first = seen.get(key)
    if (!first || first.stage !== stage || n < first.n) seen.set(key, { stage, n, t: now })
    const s = seen.get(key)!
    const rate = n > s.n ? (now - s.t) / 1000 / (n - s.n) : perItem(stage)
    current = Math.max(0, total - n) * rate
  } else {
    seen.delete(key)
  }
  const voice = panels * 4
  const render = audioOnly ? 5 : panels * 2.5 + 10
  switch (status) {
    case 'queued':
    case 'story':
      return 30 + panels * 1.5 + (audioOnly ? 0 : panels * 4.5) + voice + render
    case 'images':
      return (m ? current : panels * 4.5) + voice + render
    case 'voice':
      return (m ? current : voice) + render
    case 'video':
      return m ? current + 5 : render
    case 'checking':
    case 'redrawing':
      return m ? current : null
    default:
      return null
  }
}

export function etaText(seconds: number | null) {
  if (seconds == null) return ''
  if (seconds < 60) return 'under a minute left'
  const min = Math.round(seconds / 60)
  return min >= 90 ? `about ${Math.round(min / 60)} h left` : `about ${min} min left`
}
