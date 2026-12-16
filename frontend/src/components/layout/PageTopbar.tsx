'use client'

import { createContext, useContext, useEffect } from 'react'
import styles from './PageTopbar.module.css'
import SearchBar from './SearchBar'
import { useAuth } from '../../hooks/useAuth'
import { roleLabel } from '../../types/roleLabels'

type PageTopbarProps = {
  title: string
  sampleData?: boolean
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

export default function PageTopbar({ title, sampleData = false }: PageTopbarProps) {
  const { user, logout } = useAuth()

  return (
    <header className={styles.topbar}>
      <p>{title}</p>
      <SearchBar />
      <div className={styles.badges}>{sampleData && <span>Sample data</span>}
        {user && (
          <>
            <span>{user.name} - {roleLabel(user.role, user.roleName)} - {user.mfaEnabled ? ' 2FA on' : ' 2FA off'}</span>
            <button type="button" className={styles.logout} onClick={logout}>
              Sign out
            </button>
          </>
        )}
      </div>
    </header>
  )
}
