import type { ContentSettings } from '../api'

/** "YouTube appropriate" switch, with mature options when it's off. */
export default function ContentPicker({ value, onChange }: { value: ContentSettings; onChange: (v: ContentSettings) => void }) {
  const set = (patch: Partial<ContentSettings>) => onChange({ ...value, ...patch })
  const box = (key: 'revealingOutfits' | 'graphicViolence' | 'strongLanguage', label: string, hint: string) => (
    <label className="flex items-start gap-2">
      <input type="checkbox" className="mt-1" checked={value[key]} onChange={(e) => set({ [key]: e.target.checked })} />
      <span>
        <span className="font-medium">{label}</span>
        <span className="block text-xs text-slate-500">{hint}</span>
      </span>
    </label>
  )
  return (
    <div className="rounded-xl border border-slate-200 bg-white p-4 text-sm">
      <label className="flex items-center justify-between gap-4">
        <span>
          <span className="font-medium text-slate-700">YouTube appropriate</span>
          <span className="block text-xs text-slate-500">
            {value.youTubeSafe
              ? 'On: stories follow YouTube advertiser-friendly rules (implied deaths, no gore, romance without sex, modest outfits).'
              : 'Off: mature story for an adult audience. Not suitable for monetised YouTube.'}
          </span>
        </span>
        <button
          type="button"
          role="switch"
          aria-checked={value.youTubeSafe}
          onClick={() => set({ youTubeSafe: !value.youTubeSafe })}
          className={`relative h-7 w-12 shrink-0 rounded-full transition ${value.youTubeSafe ? 'bg-green-600' : 'bg-slate-400'}`}
        >
          <span className={`absolute top-1 h-5 w-5 rounded-full bg-white transition ${value.youTubeSafe ? 'left-6' : 'left-1'}`} />
        </button>
      </label>

      {!value.youTubeSafe && (
        <div className="mt-4 space-y-3 border-t border-slate-100 pt-4">
          <div>
            <p className="mb-1 font-medium">Romance and sex</p>
            <div className="flex flex-wrap gap-2">
              {(
                [
                  ['none', 'Kissing only'],
                  ['suggestive', 'Intimate, fade to black'],
                  ['explicit', 'Explicit in the narration'],
                ] as const
              ).map(([v, label]) => (
                <button
                  key={v}
                  type="button"
                  onClick={() => set({ romance: v })}
                  className={`rounded-full border px-3 py-1 text-xs ${value.romance === v ? 'border-indigo-600 bg-indigo-600 text-white' : 'border-slate-300 bg-white text-slate-700'}`}
                >
                  {label}
                </button>
              ))}
            </div>
          </div>
          {box('revealingOutfits', 'Revealing outfits', 'Skimpy or form-fitting clothes and suggestive poses for adult characters in the pictures.')}
          {box('graphicViolence', 'Graphic violence and death', 'Blood, wounds and on-panel deaths when the story calls for it.')}
          {box('strongLanguage', 'Strong language', 'Swearing where it suits a character.')}
          <p className="rounded-lg bg-amber-50 p-3 text-xs text-amber-900">
            Always on, whatever you choose: everyone in sexual or suggestive content is an adult (18+), characters under 18 are
            never shown suggestively, and pictures never show explicit nudity. The AI models have their own content
            policies too, so the most explicit requests may be toned down or refused.
          </p>
        </div>
      )}
    </div>
  )
}
