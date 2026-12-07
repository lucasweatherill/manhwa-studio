import { useState, type FormEvent } from 'react'
import { auth, type Me } from './api'
import { Button, inputClass } from './ui'

/** The sign-in screen, or on the very first run, creating the admin account. */
export default function SignIn({ setup, onDone }: { setup: boolean; onDone: (me: Me) => void }) {
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [again, setAgain] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    if (setup && password !== again) return setError("The passwords don't match.")
    setBusy(true)
    try {
      onDone(setup ? await auth.setup(username, password) : await auth.login(username, password))
    } catch (err) {
      setError((err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="mx-auto mt-16 max-w-sm">
      <h1 className="mb-1 text-2xl font-bold tracking-tight">Manhwa Studio</h1>
      <p className="mb-6 text-sm text-slate-600">
        {setup
          ? 'Welcome! Create your account to get started. As the first account it is the admin: it keeps the stories already on this computer, and it can add accounts for other people.'
          : 'Sign in to see your stories.'}
      </p>
      <form onSubmit={submit} className="space-y-4 rounded-xl border border-slate-200 bg-white p-6">
        <label className="block text-sm">
          <span className="mb-1 block font-medium">Username</span>
          <input className={inputClass} value={username} autoFocus autoComplete="username" onChange={(e) => setUsername(e.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block font-medium">Password</span>
          <input
            className={inputClass}
            type="password"
            value={password}
            autoComplete={setup ? 'new-password' : 'current-password'}
            onChange={(e) => setPassword(e.target.value)}
          />
          {setup && <span className="mt-1 block text-xs text-slate-500">At least 8 characters.</span>}
        </label>
        {setup && (
          <label className="block text-sm">
            <span className="mb-1 block font-medium">Password again</span>
            <input className={inputClass} type="password" value={again} autoComplete="new-password" onChange={(e) => setAgain(e.target.value)} />
          </label>
        )}
        {error && <p className="rounded bg-red-50 p-2 text-sm text-red-800">{error}</p>}
        <Button variant="primary" type="submit" busy={busy} disabled={!username || !password} className="w-full">
          {setup ? 'Create account' : 'Sign in'}
        </Button>
        {!setup && <p className="text-xs text-slate-500">Forgot your password? Ask whoever runs this app to set a new one.</p>}
      </form>
    </div>
  )
}
