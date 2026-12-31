'use client'

import { createContext, useContext, useEffect, useState } from 'react'
import styles from './PageTopbar.module.css'
import SearchBar from './SearchBar'
import { useAuth } from '../../hooks/useAuth'
import { roleLabel } from '../../types/roleLabels'

type PageTopbarProps = {
  title: string
}

// Lets a page replace the route title while it is mounted (e.g. an opened alert).
export const TopbarTitleContext = createContext<(title: string | null) => void>(() => {})

export function useTopbarTitle(title: string | null) {
  const setTitle = useContext(TopbarTitleContext)

  useEffect(() => {
    setTitle(title)
    return () => setTitle(null)
  }, [setTitle, title])
}

export default function PageTopbar({ title }: PageTopbarProps) {
  const { user, logout } = useAuth()
  const [signingOut, setSigningOut] = useState(false)
  const [signOutFailed, setSignOutFailed] = useState(false)

  async function handleSignOut() {
    setSigningOut(true)
    setSignOutFailed(false)
    try {
      await logout()
    } catch {
      setSignOutFailed(true)
      setSigningOut(false)
    }
  }

  return (
    <>
      <header className={styles.topbar}>
        <p>{title}</p>
        <SearchBar />
        <div className={styles.badges}>
          {user && (
            <>
              <span>{user.name} - {roleLabel(user.role, user.roleName)} - {user.mfaEnabled ? ' 2FA on' : ' 2FA off'}</span>
              <button type="button" className={styles.logout} onClick={handleSignOut} disabled={signingOut}>
                {signingOut ? 'Signing out…' : 'Sign out'}
              </button>
            </>
          )}
        </div>
      </header>
      {signOutFailed && (
        <p role="alert" className={styles.signOutError}>Could not sign you out. You may still be signed in. Try again.</p>
      )}
    </>
  )
}
