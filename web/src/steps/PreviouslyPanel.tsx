import { useState } from 'react'
import { projects, type Previously } from '../api'
import type { StepProps } from '../ProjectPage'
import { Field, SaveBadge, inputClass, useAutosave } from '../ui'

/**
 * A sequel's "Previously": the recap of the season before and the facts it established. The planner and writer get
 * both, so the new season picks up where the last one ended. Edits save as you type.
 */
export default function PreviouslyPanel({ project, setProject, previously }: Pick<StepProps, 'project' | 'setProject'> & { previously: Previously }) {
  const [form, setForm] = useState({ recap: previously.recap, facts: previously.facts.join('\n') })
  const lines = (text: string) => text.split('\n').map((f) => f.trim()).filter((f) => f.length > 0)
  const saveState = useAutosave(form, (f) => projects.savePreviously(project.id, f.recap, lines(f.facts)).then(setProject))
  const factCount = lines(form.facts).length

  return (
    <section className="rounded-xl border border-indigo-200 bg-indigo-50/50 p-4">
      <div className="mb-2 flex flex-wrap items-baseline justify-between gap-2">
        <h3 className="font-semibold">Previously (season {previously.season - 1})</h3>
        <SaveBadge state={saveState} />
      </div>
      <p className="mb-3 text-sm text-slate-600">
        Season {previously.season} continues{' '}
        <a className="font-medium text-indigo-700 hover:underline" href={`#/p/${previously.sourceId}/story`}>
          {previously.sourceTitle}
        </a>
        . The planner and the writer get this recap and these facts, so the story stays consistent without re-telling the last season.
      </p>
      <div className="space-y-3">
        <Field label="Recap" hint="What happened last season. Shorten or correct it as you like.">
          <textarea
            className={`${inputClass} h-36`}
            value={form.recap}
            onChange={(e) => setForm({ ...form, recap: e.target.value })}
          />
        </Field>
        <Field label={`Facts from last season (${factCount})`} hint="One per line: names, ranks, powers, items, secrets, who is where.">
          <textarea
            className={`${inputClass} h-36 font-mono text-xs`}
            value={form.facts}
            onChange={(e) => setForm({ ...form, facts: e.target.value })}
          />
        </Field>
      </div>
    </section>
  )
}
