export type RoleAccess = { name: string; displayName?: string; permissions: string[]; customerId?: number; userCount?: number }

export type PermissionInfo = { key: string; name: string; description: string; isAssignable: boolean }

export type RoleCatalog = {
  roles: RoleAccess[]
  permissions: PermissionInfo[]
}
