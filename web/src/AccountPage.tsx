import { useEffect, useState } from 'react'
import { auth, type Me, type UserRow } from './api'
import { Button, ErrorBox, inputClass } from './ui'
import { GUIDE_URL } from './guide'

export default function AccountPage({ me, setMe }: { me: Me; setMe: (m: Me) => void }) {
  const [pw, setPw] = useState({ current: '', next: '', again: '' })
  const [msg, setMsg] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  async function changePassword() {
    setError(null)
    setMsg(null)
    if (pw.next !== pw.again) return setError("The new passwords don't match.")
    try {
      await auth.changePassword(pw.current, pw.next)
      setPw({ current: '', next: '', again: '' })
      setMsg('Password changed.')
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <div className="space-y-6">
      {error && <ErrorBox message={error} onClose={() => setError(null)} />}
      <section className="rounded-xl border border-slate-200 bg-white p-5">
        <h2 className="mb-1 text-lg font-semibold">Signed in as {me.username}</h2>
        <p className="mb-4 text-sm text-slate-600">{me.isAdmin ? 'Admin: you can add and remove accounts.' : 'Your stories and spending are private to you.'}</p>
        <div className="flex flex-wrap gap-3">
          <Button
            onClick={async () => {
              setMe(await auth.resetTours())
              location.hash = '#/'
            }}
          >
            Show the guided tours again
          </Button>
          <a href={GUIDE_URL} target="_blank" rel="noreferrer" className="rounded-lg border border-slate-300 px-3 py-2 text-sm font-medium hover:bg-slate-50">
            Open the user guide ↗
          </a>
        </div>
      </section>

      <section className="rounded-xl border border-slate-200 bg-white p-5">
        <h2 className="mb-3 text-lg font-semibold">Change password</h2>
        <div className="grid max-w-md gap-3">
          <input className={inputClass} type="password" placeholder="Current password" autoComplete="current-password" value={pw.current} onChange={(e) => setPw({ ...pw, current: e.target.value })} />
          <input className={inputClass} type="password" placeholder="New password (8+ characters)" autoComplete="new-password" value={pw.next} onChange={(e) => setPw({ ...pw, next: e.target.value })} />
          <input className={inputClass} type="password" placeholder="New password again" autoComplete="new-password" value={pw.again} onChange={(e) => setPw({ ...pw, again: e.target.value })} />
          <div className="flex items-center gap-3">
            <Button variant="primary" disabled={!pw.current || !pw.next} onClick={changePassword}>
              Change password
            </Button>
            {msg && <span className="text-sm text-green-700">{msg}</span>}
          </div>
        </div>
      </section>

      {me.isAdmin && <Users me={me} onError={setError} />}
    </div>
  )
}

function Users({ me, onError }: { me: Me; onError: (m: string) => void }) {
  const [list, setList] = useState<UserRow[]>([])
  const [form, setForm] = useState({ username: '', password: '', isAdmin: false })

  const load = () => auth.users().then(setList).catch((e: Error) => onError(e.message))
  useEffect(() => {
    load()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  async function add() {
    try {
      await auth.addUser(form.username, form.password, form.isAdmin)
      setForm({ username: '', password: '', isAdmin: false })
      load()
    } catch (e) {
      onError((e as Error).message)
    }
  }

  return (
    <section className="rounded-xl border border-slate-200 bg-white p-5">
      <h2 className="mb-1 text-lg font-semibold">Accounts</h2>
      <p className="mb-4 text-sm text-slate-600">
        Each account sees only its own stories and spending. Everyone shares your OpenRouter key and the voice settings, so
        every account's spending comes out of your credit: set daily caps with care. There is no open sign-up.
      </p>
      <table className="mb-4 w-full text-sm">
        <tbody>
          {list.map((u) => (
            <tr key={u.id} className="border-t border-slate-100">
              <td className="py-2 font-medium">
                {u.username}
                {u.isAdmin && <span className="ml-2 rounded bg-slate-100 px-1.5 text-xs text-slate-600">admin</span>}
              </td>
              <td className="py-2 text-slate-500">since {new Date(u.createdAt).toLocaleDateString()}</td>
              <td className="py-2 text-right">
                <button
                  className="mr-3 text-indigo-700 hover:underline"
                  onClick={async () => {
                    const p = prompt(`New password for ${u.username} (8+ characters):`)
                    if (!p) return
                    try {
                      await auth.setUserPassword(u.id, p)
                      alert('Password set.')
                    } catch (e) {
                      onError((e as Error).message)
                    }
                  }}
                >
                  Set password
                </button>
                {u.id !== me.id && (
                  <button
                    className="text-red-700 hover:underline"
                    onClick={async () => {
                      if (!confirm(`Remove ${u.username}? Their stories stay on disk but no one can open them in the app.`)) return
                      try {
                        await auth.removeUser(u.id)
                        load()
                      } catch (e) {
                        onError((e as Error).message)
                      }
                    }}
                  >
                    Remove
                  </button>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="flex flex-wrap items-center gap-2">
        <input className={inputClass + ' w-40'} placeholder="Username" value={form.username} onChange={(e) => setForm({ ...form, username: e.target.value })} />
        <input className={inputClass + ' w-56'} type="password" placeholder="Password (8+ characters)" autoComplete="new-password" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} />
        <label className="flex items-center gap-1 text-sm">
          <input type="checkbox" checked={form.isAdmin} onChange={(e) => setForm({ ...form, isAdmin: e.target.checked })} /> Admin
        </label>
        <Button variant="primary" disabled={!form.username || !form.password} onClick={add}>
          Add account
        </Button>
      </div>
    </section>
  )
}
