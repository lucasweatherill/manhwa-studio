import { useCallback, useEffect, useState } from 'react'
import { projects, type Project } from './api'
import { ErrorBox, usd } from './ui'
import StoryStep from './steps/StoryStep'
import StyleStep from './steps/StyleStep'
import CharactersStep from './steps/CharactersStep'
import EpisodeStep from './steps/EpisodeStep'
import ArcEditor from './steps/ArcEditor'
import FinalStep from './steps/FinalStep'
import VoicesPage from './VoicesPage'
import WhatsNext, { doneTabs, useChosenVoice } from './WhatsNext'

const steps = [
  { key: 'story', label: '1. Story' },
  { key: 'style', label: '2. Art style' },
  { key: 'characters', label: '3. Characters' },
  { key: 'voice', label: '4. Voice' },
  { key: 'plan', label: '5. Plan' },
  { key: 'episode', label: '6. Episode' },
  { key: 'final', label: '7. Final video' },
]

export type StepProps = {
  project: Project
  setProject: (p: Project) => void
  run: (action: () => Promise<Project>) => Promise<boolean>
}

export default function ProjectPage({ id, step }: { id: string; step: string }) {
  const [project, setProject] = useState<Project | null>(null)
  const [error, setError] = useState<string | null>(null)
  const voice = useChosenVoice(step)

  const reload = useCallback(() => projects.get(id).then(setProject).catch((e: Error) => setError(e.message)), [id])

  useEffect(() => {
    reload()
  }, [reload])

  // Poll while an episode is being made.
  const running =
    (project?.episode?.isRunning ?? false) || Object.values(project?.partEpisodes ?? {}).some((e) => e.isRunning || e.checkStatus === 'checking' || e.checkStatus === 'redrawing') ||
    project?.episode?.checkStatus === 'checking' ||
    project?.episode?.checkStatus === 'redrawing' ||
    (project?.final?.isRunning ?? false) ||
    project?.queue?.status === 'running'
  useEffect(() => {
    if (!running) return
    const t = setInterval(reload, 2000)
    return () => clearInterval(t)
  }, [running, reload])

  const run = useCallback(async (action: () => Promise<Project>) => {
    setError(null)
    try {
      setProject(await action())
      return true
    } catch (e) {
      setError((e as Error).message)
      return false
    }
  }, [])

  if (!project) return error ? <ErrorBox message={error} /> : <p className="text-slate-500">Loading...</p>

  const props: StepProps = { project, setProject, run }
  const done = doneTabs(project, voice)
  return (
    <section>
      <div className="mb-6 flex flex-wrap items-baseline justify-between gap-2">
        <h2 className="text-xl font-semibold">{project.title}</h2>
        <span className="text-sm text-slate-500" data-tour="spent">
          Spent on this story: {usd(project.spentUsd)}
          {project.budgetUsd != null && (
            <span className={project.spentUsd >= project.budgetUsd ? 'font-semibold text-red-700' : ''}>
              {' '}of {usd(project.budgetUsd)} budget
            </span>
          )}{' '}
          <a href="#/spending" className="text-indigo-700 hover:underline">
            {project.budgetUsd != null ? 'change' : 'set a budget'}
          </a>
        </span>
      </div>
      <WhatsNext project={project} step={step} voice={voice} />
      <nav className="mb-6 flex flex-wrap gap-1 rounded-xl bg-slate-200/60 p-1" data-tour="tabs">
        {steps.map((s) => (
          <a
            key={s.key}
            data-tour={`tab-${s.key}`}
            href={`#/p/${id}/${s.key}`}
            className={`rounded-lg px-4 py-2 text-sm font-medium ${
              step === s.key ? 'bg-white text-indigo-700 shadow-sm' : 'text-slate-600 hover:text-slate-900'
            }`}
          >
            {s.label}
            {done.has(s.key) && <span className="ml-1 text-green-600" title="Done">✓</span>}
          </a>
        ))}
      </nav>
      {error && <ErrorBox message={error} onClose={() => setError(null)} />}
      {step === 'story' && <StoryStep {...props} />}
      {step === 'style' && <StyleStep {...props} />}
      {step === 'characters' && <CharactersStep {...props} />}
      {step === 'voice' && <VoicesPage />}
      {step === 'plan' && <ArcEditor {...props} />}
      {step === 'episode' && <EpisodeStep {...props} />}
      {step === 'final' && <FinalStep {...props} />}
    </section>
  )
}
