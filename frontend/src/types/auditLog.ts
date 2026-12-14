// Mirrors the DTOs of AuditLogController. Times are UTC without a time zone suffix.

export const auditCategories = [
  'Authentication',
  'UserManagement',
  'CustomerAccess',
  'Customer',
  'Case',
  'Alert',
  'Evidence',
  'Report',
  'AuditLog',
] as const
export type AuditCategory = (typeof auditCategories)[number]

export type AuditLogEntry = {
  id: number
  occurredAt: string
  userId: string | null
  userName: string
  category: AuditCategory
  action: string
  target: string
  customerId: number | null
  customerName: string | null
  ipAddress: string
}

export type AuditLogPage = {
  items: AuditLogEntry[]
  totalCount: number
  page: number
  pageSize: number
}

export type AuditLogUser = {
  userId: string
  userName: string
}

// Empty strings and 0 mean "no filter".
export type AuditLogFilters = {
  search: string
  hours: number
  userId: string
  customerId: string
  category: string
  page: number
}
