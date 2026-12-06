// Where a story stands: one state per stage plus the single most useful next step.
// Derived only from the Project the API already returns, so the story page and the stories list agree.
import type { ArcPart, Episode, Project } from './api'

export type StageState = 'done' | 'active' | 'todo' | 'blocked'
export type StageKey = 'story' | 'style' | 'characters' | 'voice' | 'plan' | 'parts' | 'final'
export type Stage = { key: StageKey; label: string; tab: string; state: StageState; detail: string; optional?: boolean }
export type NextStep = { text: string; href: string; why?: string; waiting?: boolean }
export type Progress = {
  stages: Stage[]
  next: NextStep
  partsTotal: number
  partsMade: number
  /** Short one-liner for the stories list. */
  line: string
}
/** Things that live outside the project (the narrator voice is an app-wide setting). `voice` undefined = not known yet. */
export type ProgressContext = { voice?: string | null }

const s = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`
const text = (v: string | null | undefined) => (v ?? '').trim()
const hasDetail = (p: ArcPart) => text(p.beats).length > 0 || text(p.summary).length > 0
const partMade = (ep: Episode | undefined) => !!ep && ep.status === 'done' && !!(ep.videoFile ?? ep.audioFile)

export function projectProgress(p: Project, ctx: ProgressContext = {}): Progress {
  const id = p.id
  const href = (tab: string) => `#/p/${id}/${tab}`
  const premise = text(p.premise).length > 0
  const styles = p.styles ?? []
  const style = p.chosenStyle != null ? styles[p.chosenStyle] : undefined
  const cast = p.characters ?? []
  const drawn = cast.filter((c) => c.portraitFile).length
  const accepted = cast.filter((c) => c.portraitApproved).length
  const sheets = cast.filter((c) => c.poseSheetFile || c.outfitSheetFile).length
  const arcParts = p.arc?.parts ?? []
  const partEps = p.partEpisodes ?? {}
  const rows = arcParts.map((part, i) => ({ n: i + 1, part, ep: partEps[String(i + 1)] as Episode | undefined }))
  const total = rows.length
  const made = rows.filter((r) => partMade(r.ep)).length
  const detailed = arcParts.filter(hasDetail).length
  // A part that is already made doesn't need more planning.
  const planned = rows.filter((r) => hasDetail(r.part) || partMade(r.ep)).length
  const failed = rows.filter((r) => r.ep?.status === 'failed' && !r.ep.isRunning)
  const running = rows.filter((r) => r.ep?.isRunning)
  const q = p.queue
  const queueActive = q?.status === 'running' || q?.status === 'waiting'
  const f = p.final
  const built = f?.status === 'done' && !!(f.videoFile ?? f.audioFile)
  const stale =
    built && !!f?.finishedAt && rows.some((r) => r.ep?.finishedAt && new Date(r.ep.finishedAt) > new Date(f.finishedAt!))
  const kit = { title: text(f?.youTubeTitle).length > 0, description: text(f?.description).length > 0, thumbnail: !!f?.thumbnailFile }
  const kitDone = kit.title && kit.description && kit.thumbnail
  const kitCount = [kit.title, kit.description, kit.thumbnail].filter(Boolean).length

  const stages: Stage[] = []

  stages.push({
    key: 'story',
    label: 'Story',
    tab: 'story',
    state: premise ? 'done' : 'todo',
    detail: premise ? `Premise written · ${p.targetMinutes ?? '?'} min` : 'Write the premise',
  })

  stages.push({
    key: 'style',
    label: 'Art style',
    tab: 'style',
    state: style ? 'done' : styles.length > 0 ? 'active' : premise ? 'todo' : 'blocked',
    detail: style ? style.name : styles.length > 0 ? `${s(styles.length, 'style')} to pick from` : premise ? 'Not chosen' : 'Needs a premise',
  })

  const castDone = cast.length > 0 && accepted === cast.length
  stages.push({
    key: 'characters',
    label: 'Characters',
    tab: 'characters',
    state: castDone ? 'done' : !style && drawn === 0 ? 'blocked' : cast.length > 0 ? 'active' : 'todo',
    detail:
      cast.length === 0
        ? style ? 'No cast yet' : 'Needs an art style'
        : `${drawn} of ${cast.length} drawn · ${accepted} accepted${sheets > 0 ? ` · ${s(sheets, 'sheet')}` : ''}`,
  })

  stages.push({
    key: 'voice',
    label: 'Voice',
    tab: 'voice',
    optional: true,
    state: ctx.voice ? 'done' : 'todo',
    detail: ctx.voice === undefined ? 'Checking...' : ctx.voice ? 'Narrator chosen' : 'Default (first voice)',
  })

  stages.push({
    key: 'plan',
    label: 'Plan',
    tab: 'plan',
    state: total === 0 ? (premise ? 'todo' : 'blocked') : planned === total ? 'done' : 'active',
    detail: total === 0 ? (premise ? 'No outline yet' : 'Needs a premise') : `${s(total, 'part')} · ${detailed} of ${total} detailed`,
  })

  const partBits: string[] = []
  if (total > 0) partBits.push(`${made} of ${total} made`)
  if (running.length > 0) partBits.push(`part ${running.map((r) => r.n).join(', ')} making`)
  if (failed.length > 0) partBits.push(`${failed.length} failed`)
  if (q?.status === 'waiting') partBits.push('queue waiting')
  else if (q?.status === 'running' && running.length === 0) partBits.push('queue running')
  else if (q?.status === 'stopped' && made < total) partBits.push('queue stopped')
  stages.push({
    key: 'parts',
    label: 'Parts made',
    tab: 'episode',
    state: total === 0 ? 'blocked' : made === total ? 'done' : made > 0 || running.length > 0 || queueActive ? 'active' : 'todo',
    detail: total === 0 ? (p.episode ? 'Test episode only · plan first' : 'Needs a plan') : partBits.join(' · '),
  })

  stages.push({
    key: 'final',
    label: 'Final video',
    tab: 'final',
    state:
      built && kitDone && !stale ? 'done' : built || f?.isRunning || kitCount > 0 ? 'active' : made === 0 ? 'blocked' : 'todo',
    detail: f?.isRunning
      ? 'Building...'
      : f?.status === 'failed'
        ? 'Build failed'
        : built
          ? `Built${stale ? ' (parts changed since)' : ''} · ${kitDone ? 'kit ready' : `kit ${kitCount} of 3`}`
          : made === 0
            ? 'Needs finished parts'
            : 'Not built yet',
  })

  // ---- The single most useful next step ----
  const firstUnmade = rows.find((r) => !partMade(r.ep) && !r.ep?.isRunning)
  let next: NextStep
  if (!premise) next = { text: 'Write the premise', href: href('story'), why: 'Everything else starts from the premise.' }
  else if (!style)
    next = {
      text: styles.length > 0 ? 'Choose one of the suggested art styles' : 'Pick an art style',
      href: href('style'),
      why: 'Choose an art style before drawing characters.',
    }
  else if (cast.length === 0) next = { text: 'Add the cast', href: href('characters'), why: 'Characters are drawn in the chosen style.' }
  else if (made === 0 && !castDone)
    next = {
      text: drawn < cast.length ? `Draw ${s(cast.length - drawn, 'portrait')}` : `Accept ${s(cast.length - accepted, 'portrait')}`,
      href: href('characters'),
      why: 'Accepted portraits keep characters looking the same from panel to panel.',
    }
  else if (total === 0) next = { text: 'Plan the story into parts', href: href('plan'), why: 'Parts are made from the plan.' }
  else if (failed.length > 0)
    next = {
      text: `Part ${failed[0].n} failed: open it and try again`,
      href: href(`episode?part=${failed[0].n}`),
      why: text(failed[0].ep?.error) || undefined,
    }
  else if (running.length > 0)
    next = {
      text: `Part ${running[0].n} is being made${running[0].ep?.progress ? `: ${running[0].ep.progress}` : ''}`,
      href: href(`episode?part=${running[0].n}`),
      waiting: true,
    }
  else if (q?.status === 'waiting')
    next = {
      text: `Queue waiting${q.resumeAt ? ` until ${new Date(q.resumeAt).toLocaleString()}` : ''}`,
      href: href('plan'),
      why: text(q.message) || undefined,
      waiting: true,
    }
  else if (made === 0 && detailed < total)
    next = {
      text: `Add detail to ${s(total - detailed, 'part')}`,
      href: href('plan'),
      why: 'Detailed parts (summary, beats, hook) make better episodes.',
    }
  else if (made === 0 && !ctx.voice && ctx.voice !== undefined)
    next = { text: 'Choose a narrator voice', href: href('voice'), why: 'Otherwise the first voice is used.' }
  else if (firstUnmade)
    next = {
      text: made === 0 ? `Make part ${firstUnmade.n}` : `Make part ${firstUnmade.n} (${made} of ${total} done)`,
      href: href('plan'),
      why: q?.status === 'stopped' ? 'The queue was stopped; resume it or make parts one by one.' : undefined,
    }
  else if (f?.isRunning) next = { text: 'The final video is being built', href: href('final'), waiting: true }
  else if (!built || stale)
    next = {
      text: stale ? 'Build the final video again' : 'Build the final video',
      href: href('final'),
      why: stale ? 'Some parts were remade after the last build.' : f?.status === 'failed' ? text(f.error) || undefined : undefined,
    }
  else if (!kitDone)
    next = {
      text: !kit.title || !kit.description ? 'Draft the YouTube title and description' : 'Draw the thumbnail',
      href: href('final'),
    }
  else next = { text: 'All done: download the video and upload it', href: href('final') }

  // ---- One line for the stories list ----
  const bits: string[] = []
  if (!premise) bits.push('Premise to write')
  else if (total === 0) bits.push(style ? `${s(cast.length, 'character')}` : 'Style to choose', 'Plan to make')
  else {
    bits.push(planned === total ? 'Plan ready' : `Plan: ${detailed} of ${total} detailed`)
    bits.push(`${made} of ${s(total, 'part')} made`)
    if (failed.length > 0) bits.push(`${failed.length} failed`)
    if (running.length > 0 || queueActive) bits.push('making...')
    if (built) bits.push(stale ? 'final out of date' : kitDone ? 'final ready' : 'final built')
  }

  return { stages, next, partsTotal: total, partsMade: made, line: bits.join(' · ') }
}
