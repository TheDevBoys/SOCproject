'use client'

import type { ReactNode } from 'react'
import { usePathname } from 'next/navigation'
import { useAuth } from '../../../src/hooks/useAuth'
import { canRequestAccess } from '../../../src/utils/accessRequests'
import Page, { PageHeader } from '../../../src/components/ui/Page'
import Tabs from '../../../src/components/ui/Tabs'

const sections = [
  { id: '/account', href: '/account', label: 'Profile' },
  { id: '/account/security', href: '/account/security', label: 'Security' },
  { id: '/account/customer-access', href: '/account/customer-access', label: 'Customer access' },
]

export default function AccountLayout({ children }: { children: ReactNode }) {
  const pathname = usePathname()
  const { user } = useAuth()
  const visibleSections = sections.filter(section =>
    section.href !== '/account/customer-access' || (user && canRequestAccess(user.role)))

  return (
    <Page>
      <PageHeader title="My account" />
      <Tabs label="Account sections" items={visibleSections} selected={pathname} />
      {children}
    </Page>
  )
}
