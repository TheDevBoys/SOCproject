'use client'

import { createContext, useCallback, useEffect, useState, type ReactNode } from 'react'
import { useRouter } from 'next/navigation'
import { getCurrentUser, logout as logoutRequest } from '../../services/auth'
import type { CurrentUser } from '../../types/auth'
import Button from '../ui/Button'
import Message from '../ui/Message'
import Page from '../ui/Page'

export type AuthContextValue = {
  user: CurrentUser | null
  logout: () => Promise<void>
  refresh: () => Promise<void>
}

// The single AuthContext for the app. Consume it through the useAuth hook.
export const AuthContext = createContext<AuthContextValue>({
  user: null,
  logout: async () => {},
  refresh: async () => {},
})

// Wraps the (protected) route group: loads the signed-in user once and keeps it
// across client-side navigation. Children render only after the session is verified.
export default function AuthProvider({ children }: { children: ReactNode }) {
  const router = useRouter()
  const [user, setUser] = useState<CurrentUser | null>(null)
  const [failed, setFailed] = useState(false)

  const refresh = useCallback(async () => {
    try {
      const current = await getCurrentUser()
      setFailed(false)
      setUser(current)
      if (!current) router.replace('/login')
    } catch {
      setFailed(true)
    }
  }, [router])

  useEffect(() => {
    void refresh()

    // Pick up permission changes or an expired session when the tab is reopened.
    function revalidate() {
      if (document.visibilityState === 'visible') void refresh()
    }

    document.addEventListener('visibilitychange', revalidate)
    return () => document.removeEventListener('visibilitychange', revalidate)
  }, [refresh])

  async function logout() {
    await logoutRequest()
    setUser(null)
    router.replace('/login')
  }

  if (failed && !user) {
    return (
      <Page>
        <Message>Could not verify your session. Try again in a moment.</Message>
        <div><Button variant="secondary" onClick={() => void refresh()}>Try again</Button></div>
      </Page>
    )
  }

  if (!user) {
    return null
  }

  return <AuthContext.Provider value={{ user, logout, refresh }}>{children}</AuthContext.Provider>
}
