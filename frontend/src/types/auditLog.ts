// Mirrors the DTOs of AuditLogController. Times are UTC without a time zone suffix.

export const auditCategories = [
  'Authentication',
  'UserManagement',
  'RoleManagement',
  'CustomerAccess',
  'Customer',
  'Case',
  'Alert',
  'Evidence',
  'Report',
  'Retention',
  'AuditLog',
] as const
export type AuditCategory = (typeof auditCategories)[number]

export const auditResults = ['Success', 'Failure', 'Unknown'] as const
export type AuditResult = (typeof auditResults)[number]

export type AuditLogEntry = {
  id: number
  occurredAt: string
  actorId: string | null
  actorName: string
  category: AuditCategory
  action: string
  targetType: string | null
  targetId: string | null
  targetName: string | null
  customerId: number | null
  customerName: string | null
  ipAddress: string | null
  success: boolean | null
  details: string | null
}

export type AuditLogPage = {
  items: AuditLogEntry[]
  totalCount: number
  page: number
  pageSize: number
  canViewIpAddresses: boolean
}

export type AuditLogActor = {
  actorId: string
  actorName: string
}

// Empty strings and 0 mean "no filter".
export type AuditLogFilters = {
  search: string
  hours: number
  from: string
  to: string
  actorId: string
  customerId: string
  category: string
  result: string
  page: number
}
