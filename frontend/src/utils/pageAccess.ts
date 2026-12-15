// Which permission each page needs. The menu and the page guard in the (protected) layout
// both read this list, so a page is hidden and blocked by the same rule.
// Pages that are not listed (Dashboard, My account) are open to every signed-in user.
// This only shapes the interface: the backend checks the same permissions on its endpoints.
const pagePermissions: { path: string; permission: string }[] = [
  { path: '/alert-queue', permission: 'alert.read' },
  { path: '/cases', permission: 'ticket.read' },
  { path: '/customers', permission: 'customer.read' },
  { path: '/users-roles', permission: 'user.read' },
  // Managing customer access needs role management, which only Superusers have.
  { path: '/customer-access', permission: 'role.manage' },
  { path: '/retention-policy', permission: 'retention.read' },
  { path: '/audit-log', permission: 'audit.read' },
  { path: '/reports', permission: 'report.read' },
]

// The permission a page needs, or null when every signed-in user may open it.
// A sub-page such as /cases/4 needs the same permission as /cases.
export function requiredPermission(pathname: string): string | null {
  const page = pagePermissions.find(item => pathname === item.path || pathname.startsWith(`${item.path}/`))
  return page?.permission ?? null
}

export function canOpenPage(pathname: string, permissions: readonly string[]): boolean {
  const permission = requiredPermission(pathname)
  return permission === null || permissions.includes(permission)
}
