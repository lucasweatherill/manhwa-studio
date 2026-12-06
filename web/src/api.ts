export type Settings = { voiceModel: string; voice: string | null }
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
