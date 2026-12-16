'use client'

import type { ReactNode } from 'react'
import Link from 'next/link'
import { usePathname } from 'next/navigation'
import { useAuth } from '../../../src/hooks/useAuth'
import { canRequestAccess } from '../../../src/utils/accessRequests'
import styles from './page.module.css'

const sections = [
  { href: '/account', label: 'Profile' },
  { href: '/account/security', label: 'Security' },
  { href: '/account/customer-access', label: 'Customer access' },
]

export default function AccountLayout({ children }: { children: ReactNode }) {
  const pathname = usePathname()
  const { user } = useAuth()
  const visibleSections = sections.filter(section =>
    section.href !== '/account/customer-access' || (user && canRequestAccess(user.role)))

  return (
    <main className={styles.main}>
      <h1>My account</h1>
      <nav className={styles.tabs} aria-label="Account sections">
        {visibleSections.map(section => (
          <Link key={section.href} href={section.href} className={pathname === section.href ? styles.selectedTab : undefined} aria-current={pathname === section.href ? 'page' : undefined}>{section.label}</Link>
        ))}
      </nav>
      {children}
    </main>
  )
}
