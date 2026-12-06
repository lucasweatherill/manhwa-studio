// Rough cost estimates shown on buttons before you click. Real costs come back from OpenRouter and are added up.
// Opus (planning) is about $5 per million tokens in and $25 per million out.
export const PLAN_COST = {
  draft: 0.05, // brief outline of the whole story
  revise: 0.05, // whole outline rewritten from notes
  revisePart: 0.02, // one part rewritten
  moments: 0.02, // key moments found in the plan
  review: 0.06, // the editor reads the whole plan and gives notes
  detail: (parts: number) => 0.01 + parts * 0.015, // summary, beats and hook per part
}
// Per panel: FLUX 1K image (fast $0.0075, quality $0.015) plus a share of the GLM story call.
export const PER_PANEL = 0.012
export const PER_LINE_VOICE_ONLY = 0.0003
export const STORY_BASE = 0.01
export const episodeCost = (panels: number, audioOnly: boolean) =>
  STORY_BASE + panels * (audioOnly ? PER_LINE_VOICE_ONLY : PER_PANEL)
/** An estimate, to the cent (at least one cent). */
export const approx = (n: number) => '$' + Math.max(0.01, n).toFixed(2)
