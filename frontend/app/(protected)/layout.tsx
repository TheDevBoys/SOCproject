'use client'

import { useState, type ReactNode } from 'react'
import Link from 'next/link'
import { usePathname } from 'next/navigation'
import AuthProvider from '../../src/components/auth/AuthProvider'
import Sidebar from '../../src/components/layout/Sidebar'
import PageTopbar, { TopbarTitleContext } from '../../src/components/layout/PageTopbar'
import { useAuth } from '../../src/hooks/useAuth'
import { canOpenPage, requiredPermission } from '../../src/utils/pageAccess'
import styles from './layout.module.css'

const pages: Record<string, { title: string; sampleData: boolean }> = {
  '/dashboard': { title: 'Dashboard', sampleData: false },
  '/alert-queue': { title: 'Workspace / Alert queue', sampleData: false },
  '/cases': { title: 'Workspace / Cases', sampleData: false },
  '/customers': { title: 'Management / Customers', sampleData: false },
  '/users-roles': { title: 'Management / Users & roles', sampleData: false },
  '/customer-access': { title: 'Management / Customer access', sampleData: false },
  '/retention-policy': { title: 'Management / Retention policy', sampleData: false },
  '/audit-log': { title: 'Management / Audit log', sampleData: false },
  '/reports': { title: 'Reporting / SOC reports', sampleData: false },
  '/account': { title: 'My account / Profile', sampleData: false },
  '/account/customer-access': { title: 'My account / Customer access', sampleData: false },
  '/account/security': { title: 'My account / Security', sampleData: false },
}

export default function ProtectedLayout({ children }: { children: ReactNode }) {
  const pathname = usePathname()
  const [collapsed, setCollapsed] = useState(false)
  const [titleOverride, setTitleOverride] = useState<string | null>(null)
  const page = pages[pathname] ?? { title: '', sampleData: false }

  return (
    <AuthProvider>
      <TopbarTitleContext.Provider value={setTitleOverride}>
        <div className={[styles.shell, collapsed && styles.collapsedShell].filter(Boolean).join(' ')}>
          <Sidebar collapsed={collapsed} onToggle={() => setCollapsed(value => !value)} />
          <Workspace title={titleOverride ?? page.title} sampleData={page.sampleData}>
            {children}
          </Workspace>
        </div>
      </TopbarTitleContext.Provider>
    </AuthProvider>
  )
}

// Sits inside AuthProvider, so it knows the signed-in user and their permissions.
// Someone who types the URL of a page they may not open sees a message instead of the page.
function Workspace({ title, sampleData, children }: { title: string; sampleData: boolean; children: ReactNode }) {
  const pathname = usePathname()
  const { user } = useAuth()
  const allowed = canOpenPage(pathname, user?.permissions ?? [])

  return (
    <div className={styles.workspace}>
      <PageTopbar title={title} sampleData={sampleData && allowed} />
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
