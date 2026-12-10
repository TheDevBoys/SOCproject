'use client'

import { useState, type ReactNode } from 'react'
import { usePathname } from 'next/navigation'
import AuthProvider from '../../src/components/auth/AuthProvider'
import Sidebar from '../../src/components/layout/Sidebar'
import PageTopbar, { TopbarTitleContext } from '../../src/components/layout/PageTopbar'
import styles from './layout.module.css'

const pages: Record<string, { title: string; sampleData: boolean }> = {
  '/dashboard': { title: 'Dashboard', sampleData: true },
  '/alert-queue': { title: 'Workspace / Alert queue', sampleData: true },
  '/cases': { title: 'Workspace / Cases', sampleData: false },
  '/customers': { title: 'Management / Customers', sampleData: true },
  '/users-roles': { title: 'Management / Users & roles', sampleData: false },
  '/customer-access': { title: 'Management / Customer access', sampleData: true },
  '/retention-policy': { title: 'Management / Retention policy', sampleData: true },
  '/audit-log': { title: 'Management / Audit log', sampleData: true },
  '/reports': { title: 'Reporting / SOC reports', sampleData: true },
  '/account': { title: 'My account / Profile', sampleData: false },
  '/account/security': { title: 'My account / Security', sampleData: true },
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
          <div className={styles.workspace}>
            <PageTopbar title={titleOverride ?? page.title} sampleData={page.sampleData} />
            {children}
          </div>
        </div>
      </TopbarTitleContext.Provider>
    </AuthProvider>
  )
}
