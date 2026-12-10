'use client'

import type { ReactNode } from 'react'
import Link from 'next/link'
import { usePathname } from 'next/navigation'
import styles from './page.module.css'

export default function AccountLayout({ children }: { children: ReactNode }) {
  const isSecurity = usePathname() === '/account/security'

  return (
    <main className={styles.main}>
      <h1>My account</h1>
      <nav className={styles.tabs} aria-label="Account sections">
        <Link href="/account" className={!isSecurity ? styles.selectedTab : undefined} aria-current={!isSecurity ? 'page' : undefined}>Profile</Link>
        <Link href="/account/security" className={isSecurity ? styles.selectedTab : undefined} aria-current={isSecurity ? 'page' : undefined}>Security</Link>
      </nav>
      {children}
    </main>
  )
}
