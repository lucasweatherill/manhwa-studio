export type Settings = {
  voiceModel: string
  voice: string | null
  dailyCapUsd: number | null
  confirmAboveUsd: number | null
}
export type Status = { hasKey: boolean; dataDir: string; settings: Settings }
export type Voice = { id: string; name: string | null; details: string | null; hasSample: boolean }
export type VoiceList = { model: string; sampleText: string; selected: string | null; voices: Voice[] }

export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message)
  }
}

async function call<T>(url: string, init?: RequestInit): Promise<T> {
  const res = await fetch(url, {
    ...init,
    headers: init?.body ? { 'Content-Type': 'application/json' } : undefined,
  })
  if (res.status === 401 && !url.startsWith('/api/auth/')) {
    // Signed out (or the session ended): show the sign-in screen.
    window.dispatchEvent(new Event('manhwa:signed-out'))
  }
  if (!res.ok) {
    let message = `${res.status} ${res.statusText}`
    try {
      const problem = await res.json()
      message = problem.detail ?? problem.title ?? message
    } catch {
      // not JSON
    }
    throw new ApiError(res.status, message)
  }
  return res.json() as Promise<T>
}

export const api = {
  status: () => call<Status>('/api/status'),
  voices: (refresh = false) => call<VoiceList>(`/api/voices${refresh ? '?refresh=true' : ''}`),
  recordSample: (voiceId: string) =>
    call<{ recorded: boolean }>('/api/voices/sample', { method: 'POST', body: JSON.stringify({ voiceId }) }),
  sampleUrl: (voiceId: string) => `/api/voices/sample?voiceId=${encodeURIComponent(voiceId)}`,
  addVoice: (idOrLink: string, name: string) =>
    call<Voice>('/api/voices/custom', { method: 'POST', body: JSON.stringify({ idOrLink, name }) }),
  chooseVoice: (voiceId: string) =>
    call<Settings>('/api/settings/voice', { method: 'PUT', body: JSON.stringify({ voiceId }) }),
}

// ---------- Projects ----------

export type StyleOption = { name: string; pitch: string; prompt: string; sampleFile: string | null }
export type Character = {
  id: string
  name: string
  role: string
  sex: string
  age: number
  race: string
  hairColour: string
  hairStyle?: string
  eyeColour: string
  heightCm: number
  bodyStyle: string
  traits: string
  outfit: string
  portraitFile: string | null
  portraitApproved: boolean
  /** Voice for this character's quoted lines when character voices are on; null = the narrator says them. */
  voice?: string | null
  outfits: Outfit[]
  keyDetails?: string
  palette?: { name: string; hex: string }[]
  views?: Record<string, string>
  turnaroundFile?: string | null
  expressionSheetFile?: string | null
  poseSheetFile: string | null
  outfitSheetFile: string | null
  stages: CharacterStage[]
}
export type CharacterStage = { id: string; label: string; fromPart: number; changes: string; portraitFile: string | null }
export type ArcPart = { locked?: boolean; title: string; pace: string; panels: number; outline: string; summary: string; beats: string; endsOn: string }
export type ArcMoment = { part: number; kind: string; label: string }
export type StoryArc = {
  logline: string
  pacing: string
  parts: ArcPart[]
  ending: string
  moments?: ArcMoment[]
  plannedForPanels: number
  costUsd: number
  createdAt: string
  label?: string
  savedAt?: string
}
export type Outfit = { name: string; description: string }
/** How the narrator says a name or made-up word. Only the text sent to the voice changes. */
export type Pronunciation = { word: string; sayAs: string }
export type EpisodePanel = {
  shot: string
  characters: string[]
  imagePrompt: string
  narration: string
  /** Who says each quoted line in the narration, in order (character voices). */
  speakers?: string[]
  imageFile: string | null
  audioFile: string | null
  part: number
  beat: string | null
  check?: PanelCheck | null
}
export type Episode = {
  mode: 'test' | 'full' | 'part'
  part: number
  audioOnly: boolean
  audioFile: string | null
  status: 'queued' | 'story' | 'images' | 'voice' | 'video' | 'done' | 'failed'
  progress: string
  error: string | null
  title: string | null
  panelCount: number
  panels: EpisodePanel[]
  videoFile: string | null
  videoSeconds: number | null
  costUsd: number
  startedAt: string
  finishedAt: string | null
  isRunning: boolean
  edited: boolean
  captionsBurned: boolean
  checkStatus: '' | 'checking' | 'redrawing' | 'done' | 'failed'
  checkProgress: string
}
export type PanelCheck = { verdict: 'ok' | 'flagged' | 'accepted'; problem: string; score: number; imageFile: string | null }
export type ReviewNote = {
  id: string
  part: number
  kind: string
  severity: 'big' | 'small'
  issue: string
  suggestion: string
  state: 'open' | 'applied' | 'dismissed'
}
export type ArcReview = { summary: string; notes: ReviewNote[]; costUsd: number; createdAt: string }
export type PartQueue = {
  status: 'running' | 'waiting' | 'done' | 'stopped' | 'failed'
  audioOnly: boolean
  parts: number[]
  current: number
  done: number[]
  resumeAt: string | null
  message: string
  startedAt: string
  finishedAt: string | null
}
export type Chapter = { seconds: number; title: string }
export type FinalCut = {
  status: '' | 'building' | 'done' | 'failed'
  progress: string
  error: string | null
  audioOnly: boolean
  videoFile: string | null
  audioFile: string | null
  seconds: number | null
  parts: number[]
  chapters: Chapter[]
  youTubeTitle: string
  description: string
  tags: string
  thumbnailIdea: string
  thumbnailText: string
  thumbnailFile: string | null
  costUsd: number
  startedAt: string | null
  finishedAt: string | null
  isRunning: boolean
}
export type Project = {
  id: string
  title: string
  genre: string
  premise: string
  narrationStyle: string
  content: ContentSettings
  targetMinutes: number
  wordsPerPanel: number
  keyScene: string | null
  arc: StoryArc | null
  arcHistory: StoryArc[]
  partEpisodes: Record<string, Episode>
  final: FinalCut | null
  bible: Record<string, string[]>
  queue: PartQueue | null
  review: ArcReview | null
  burnCaptions: boolean
  characterVoices: boolean
  pronunciations: Pronunciation[]
  styles: StyleOption[]
  chosenStyle: number | null
  characters: Character[]
  episode: Episode | null
  spentUsd: number
  budgetUsd: number | null
  fullPanelCount: number
  updatedAt: string
  previously?: Previously | null
}
/** For a sequel: what happened in the season before, given to the planner and writer. */
export type Previously = { sourceId: string; sourceTitle: string; season: number; recap: string; facts: string[] }
export type ContentSettings = {
  youTubeSafe: boolean
  romance: 'none' | 'suggestive' | 'explicit'
  revealingOutfits: boolean
  graphicViolence: boolean
  strongLanguage: boolean
}
export type ProjectSummary = { id: string; title: string; genre: string; updatedAt: string; spentUsd: number; characters: number }
export type StoryFields = Pick<Project, 'title' | 'genre' | 'content' | 'premise' | 'narrationStyle' | 'targetMinutes' | 'wordsPerPanel'>

const P = (id: string) => `/api/projects/${encodeURIComponent(id)}`
const post = <T,>(url: string, body: unknown = {}) => call<T>(url, { method: 'POST', body: JSON.stringify(body) })
const put = <T,>(url: string, body: unknown) => call<T>(url, { method: 'PUT', body: JSON.stringify(body) })

export type SpendRow = { name: string; cost: number; today: number; calls: number }
export type StorySpend = {
  id: string
  title: string
  budgetUsd: number | null
  spent: number
  today: number
  byKind: Record<string, number>
}
export type Spending = {
  today: number
  week: number
  dailyCapUsd: number | null
  confirmAboveUsd: number | null
  since: string
  days: { day: string; cost: number }[]
  byKind: SpendRow[]
  byModel: SpendRow[]
  stories: StorySpend[]
  other: number
}

export const spending = {
  get: () => call<Spending>('/api/spending'),
  saveSettings: (dailyCapUsd: number | null, confirmAboveUsd: number | null) =>
    put<Settings>('/api/spending/settings', { dailyCapUsd, confirmAboveUsd }),
  setBudget: (id: string, budgetUsd: number | null) => put<Project>(`${P(id)}/budget`, { budgetUsd }),
}

export const projects = {
  list: () => call<ProjectSummary[]>('/api/projects'),
  create: (title: string) => post<Project>('/api/projects', { title }),
  get: (id: string) => call<Project>(P(id)),
  duplicate: (id: string) => post<Project>(`${P(id)}/duplicate`),
  remove: (id: string) => call<object>(P(id), { method: 'DELETE' }),
  saveStory: (id: string, story: StoryFields) => put<Project>(P(id), story),
  suggestStyles: (id: string) => post<Project>(`${P(id)}/styles/suggest`),
  stylePresets: (id: string) => post<Project>(`${P(id)}/styles/presets`),
  styleWorld: (id: string) => call<{ world: string | null; hasPresets: boolean }>(`${P(id)}/styles/world`),
  drawStyle: (id: string, i: number) => post<Project>(`${P(id)}/styles/${i}/sample`),
  editStyle: (id: string, i: number, name: string, prompt: string) => put<Project>(`${P(id)}/styles/${i}`, { name, prompt }),
  addStyle: (id: string, name: string, prompt: string) => post<Project>(`${P(id)}/styles/custom`, { name, prompt }),
  chooseStyle: (id: string, index: number) => put<Project>(`${P(id)}/styles/choose`, { index }),
  saveCharacters: (id: string, characters: Character[]) => put<Project>(`${P(id)}/characters`, characters),
  suggestCast: (id: string) => post<Project>(`${P(id)}/characters/suggest`),
  drawPortrait: (id: string, cid: string) => post<Project>(`${P(id)}/characters/${cid}/portrait`),
  suggestOutfits: (id: string, cid: string) => post<Project>(`${P(id)}/characters/${cid}/outfits/suggest`),
  drawSheet: (id: string, cid: string, page: 'expressions' | 'poses' | 'outfits') =>
    post<Project>(`${P(id)}/characters/${cid}/sheet/${page}`),
  /** Draws every turnaround view, or with a view just that one (with an optional note on what to fix). */
  drawTurnaround: (id: string, cid: string, view?: string, note?: string) =>
    post<Project>(`${P(id)}/characters/${cid}/turnaround`, { view: view ?? null, note: note ?? null }),
  drawStage: (id: string, cid: string, sid: string) => post<Project>(`${P(id)}/characters/${cid}/stages/${sid}/portrait`),
  planArc: (id: string) => post<Project>(`${P(id)}/arc/plan`),
  saveArc: (id: string, arc: StoryArc) => put<Project>(`${P(id)}/arc`, arc),
  reviseArc: (id: string, note: string) => post<Project>(`${P(id)}/arc/revise`, { note }),
  revisePart: (id: string, index: number, note: string) => post<Project>(`${P(id)}/arc/parts/${index}/revise`, { note }),
  detailArc: (id: string, parts?: number[]) => post<Project>(`${P(id)}/arc/detail`, { parts }),
  approvePortrait: (id: string, cid: string, approved: boolean) =>
    put<Project>(`${P(id)}/characters/${cid}/approve`, { approved }),
  startEpisode: (id: string, mode: 'test' | 'full', audioOnly = false, newStory = false, part = 0) =>
    post<Project>(`${P(id)}/episode`, { mode, audioOnly, newStory, part }),
  editPanel: (id: string, part: number, index: number, edit: { narration?: string; imagePrompt?: string }) =>
    put<Project>(`${P(id)}/episode/${part}/panels/${index}`, edit),
  redrawPanel: (id: string, part: number, index: number, imagePrompt?: string) =>
    post<Project>(`${P(id)}/episode/${part}/panels/${index}/redraw`, { imagePrompt }),
  revoicePanel: (id: string, part: number, index: number) => post<Project>(`${P(id)}/episode/${part}/panels/${index}/voice`),
  fillBeat: (id: string, slot: number, part: number, beat: number) => post<Project>(`${P(id)}/episode/${slot}/fill`, { part, beat }),
  saveBible: (id: string, part: number, facts: string[]) => put<Project>(`${P(id)}/bible/${part}`, { facts }),
  collectBible: (id: string, part: number) => post<Project>(`${P(id)}/bible/${part}/collect`),
  findMoments: (id: string) => post<Project>(`${P(id)}/arc/moments`),
  reviewArc: (id: string) => post<Project>(`${P(id)}/arc/review`),
  setNoteStates: (id: string, states: Record<string, string>) => put<Project>(`${P(id)}/arc/review/notes`, { states }),
  startQueue: (id: string, audioOnly: boolean) => post<Project>(`${P(id)}/queue`, { audioOnly }),
  resumeQueue: (id: string) => post<Project>(`${P(id)}/queue/resume`),
  stopQueue: (id: string) => post<Project>(`${P(id)}/queue/stop`),
  buildFinal: (id: string, audioOnly: boolean) => post<Project>(`${P(id)}/final`, { audioOnly }),
  draftKit: (id: string) => post<Project>(`${P(id)}/final/kit`),
  saveKit: (id: string, kit: { title?: string; description?: string; tags?: string; thumbnailIdea?: string; thumbnailText?: string }) =>
    put<Project>(`${P(id)}/final/kit`, kit),
  drawThumbnail: (id: string) => post<Project>(`${P(id)}/final/thumbnail`),
  restoreArc: (id: string, index: number) => post<Project>(`${P(id)}/arc/restore`, { index }),
  fitArc: (id: string) => post<Project>(`${P(id)}/arc/fit`),
  checkPanels: (id: string, slot: number, all = false) => post<Project>(`${P(id)}/episode/${slot}/check`, { all }),
  redrawFlagged: (id: string, slot: number) => post<Project>(`${P(id)}/episode/${slot}/check/redraw`),
  acceptPanel: (id: string, slot: number, index: number) => post<Project>(`${P(id)}/episode/${slot}/panels/${index}/accept`),
  captions: (id: string, slot: number) => `${P(id)}/episode/${slot}/captions.srt`,
  finalCaptions: (id: string) => `${P(id)}/final/captions.srt`,
  setBurnCaptions: (id: string, burn: boolean) => put<Project>(`${P(id)}/captions`, { burn }),
  setCharacterVoices: (id: string, enabled: boolean) => put<Project>(`${P(id)}/character-voices`, { enabled }),
  startSequel: (id: string) => post<Project>(`${P(id)}/sequel`),
  savePreviously: (id: string, recap: string, facts: string[]) => put<Project>(`${P(id)}/previously`, { recap, facts }),
  file: (id: string, name: string) => `${P(id)}/files/${encodeURIComponent(name)}`,
  savePronunciations: (id: string, list: Pronunciation[]) => put<Project>(`${P(id)}/pronunciations`, list),
  suggestPronunciations: (id: string) => post<Project>(`${P(id)}/pronunciations/suggest`),
  /** Speaks `text` in the chosen voice; returns an MP3 to play (not stored). */
  pronunciationSample: async (id: string, text: string) => {
    const res = await fetch(`${P(id)}/pronunciations/sample`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ text }),
    })
    if (!res.ok) {
      let message = `${res.status} ${res.statusText}`
      try {
        const problem = await res.json()
        message = problem.detail ?? problem.title ?? message
      } catch {
        // not JSON
      }
      throw new ApiError(res.status, message)
    }
    return res.blob()
  },
}

export type Me = { id: string; username: string; isAdmin: boolean; toursSeen: string[] }
export type UserRow = { id: string; username: string; isAdmin: boolean; createdAt: string }

export const auth = {
  me: () => call<{ needsSetup: boolean; user: Me | null }>('/api/auth/me'),
  setup: (username: string, password: string) => post<Me>('/api/auth/setup', { username, password }),
  login: (username: string, password: string) => post<Me>('/api/auth/login', { username, password }),
  logout: () => post<object>('/api/auth/logout'),
  changePassword: (current: string, next: string) => put<object>('/api/account/password', { current, new: next }),
  tourSeen: (tour: string) => put<Me>('/api/account/tours', { tour }),
  resetTours: () => put<Me>('/api/account/tours', { reset: true }),
  users: () => call<UserRow[]>('/api/account/users'),
  addUser: (username: string, password: string, isAdmin: boolean) => post<UserRow>('/api/account/users', { username, password, isAdmin }),
  setUserPassword: (id: string, password: string) => put<object>(`/api/account/users/${id}/password`, { password }),
  removeUser: (id: string) => call<object>(`/api/account/users/${id}`, { method: 'DELETE' }),
}
