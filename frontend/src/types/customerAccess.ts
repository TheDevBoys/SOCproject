import type { Customer } from './customer'

export type CustomerAccessGrant = Customer & {
  accessLevel: AccessLevel
  expiresAt: string | null
  grantedByName: string | null
}

export type GrantedAccessLevel = Exclude<AccessLevel, 'NoAccess'>

export type AccessLevel = 'NoAccess' | 'ReadOnly' | 'FullAccess'

export type CustomerAccess = {
  userId: number
  customer: string
  access: AccessLevel
  expires: string
  grantedBy: string
}

export type AccessRequest = {
  id: number
  userId: number
  customer: string
  reason: string
  duration: string
}

// Mirrors DTOs/AccessRequestDto.cs: a request from the backend.
export type OpenAccessRequest = {
  id: number
  userId: string
  userName: string
  // Role key, for example "Tier1".
  userRole: string
  customerId: number
  customerName: string
  reason: string
  durationInHours: number | null
  durationNote: string | null
  status: 'Pending' | 'Approved' | 'Rejected'
  // UTC, without a time zone suffix.
  requestedAt: string
  // Null until a Superuser has decided.
  decidedAt: string | null
}

// Mirrors DTOs/MyCustomerAccessDto.cs.
export type MyCustomerAccess = {
  customerId: number
  customerName: string
  accessLevel: GrantedAccessLevel
  // UTC. Null when the access has no end date.
  expiresAt: string | null
}

// Mirrors DTOs/CreateAccessRequestDto.cs.
export type NewAccessRequest = {
  customerId: number
  reason: string
  durationInHours: number
}
