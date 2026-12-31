'use client'

import { useEffect, useState, type ReactNode } from 'react'
import Link from 'next/link'
import { usePathname } from 'next/navigation'
import AuthProvider from '../../src/components/auth/AuthProvider'
import Sidebar from '../../src/components/layout/Sidebar'
import PageTopbar, { TopbarTitleContext } from '../../src/components/layout/PageTopbar'
import { useAuth } from '../../src/hooks/useAuth'
import { canOpenPage, requiredPermission } from '../../src/utils/pageAccess'
import styles from './layout.module.css'

const pageTitles: Record<string, string> = {
  '/dashboard': 'Dashboard',
  '/alert-queue': 'Workspace / Alert queue',
  '/cases': 'Workspace / Cases',
  '/customers': 'Management / Customers',
  '/users-roles': 'Management / Users & roles',
  '/customer-access': 'Management / Customer access',
  '/retention-policy': 'Management / Retention policy',
  '/audit-log': 'Management / Audit log',
  '/reports': 'Reporting / SOC reports',
  '/account': 'My account / Profile',
  '/account/customer-access': 'My account / Customer access',
  '/account/security': 'My account / Security',
}

export default function ProtectedLayout({ children }: { children: ReactNode }) {
  const pathname = usePathname()
  const [collapsed, setCollapsed] = useState(false)
  const [narrow, setNarrow] = useState(false)
  const [titleOverride, setTitleOverride] = useState<string | null>(null)

  useEffect(() => {
    const query = window.matchMedia('(max-width: 700px)')
    const update = () => {
      setNarrow(query.matches)
      setCollapsed(query.matches)
    }
    update()
    query.addEventListener('change', update)
    return () => query.removeEventListener('change', update)
  }, [])

  useEffect(() => {
    if (narrow) setCollapsed(true)
  }, [narrow, pathname])

  return (
    <AuthProvider>
      <TopbarTitleContext.Provider value={setTitleOverride}>
        <div className={[styles.shell, collapsed && styles.collapsedShell].filter(Boolean).join(' ')}>
          <Sidebar collapsed={collapsed} onToggle={() => setCollapsed(value => !value)} />
          {narrow && !collapsed && <div className={styles.backdrop} onClick={() => setCollapsed(true)} />}
          <Workspace title={titleOverride ?? pageTitles[pathname] ?? ''}>
            {children}
          </Workspace>
        </div>
      </TopbarTitleContext.Provider>
    </AuthProvider>
  )
}

// Sits inside AuthProvider, so it knows the signed-in user and their permissions.
// Someone who types the URL of a page they may not open sees a message instead of the page.
function Workspace({ title, children }: { title: string; children: ReactNode }) {
  const pathname = usePathname()
  const { user } = useAuth()
  const allowed = canOpenPage(pathname, user?.permissions ?? [])

  return (
    <div className={styles.workspace}>
      <PageTopbar title={title} />
      {allowed ? children : <NoAccess permission={requiredPermission(pathname)} />}
    </div>
  )
}

function NoAccess({ permission }: { permission: string | null }) {
  return (
    <main className={styles.noAccess}>
      <h1>You don&apos;t have access to this page</h1>
      <p>
        Your role does not include the permission this page needs
        {permission && <> (<code>{permission}</code>)</>}. Ask a Superuser if you need access.
      </p>
      <Link href="/dashboard">Go to the dashboard</Link>
    </main>
  )
}
