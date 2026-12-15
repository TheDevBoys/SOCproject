import type { OpenAccessRequest } from '../types/customerAccess'
import type { UserRole } from '../types/user'

// The backend checks this too. Customers may never see who the other customers are,
// and Superusers already have access to every customer.
export function canRequestAccess(role: UserRole): boolean {
  return role !== 'Customer' && role !== 'Superuser'
}

// The backend accepts 1 hour up to 30 days.
export const durationOptions = [
  { hours: 2, label: '2 hours' },
  { hours: 8, label: '8 hours' },
  { hours: 24, label: '1 day' },
  { hours: 48, label: '2 days' },
  { hours: 24 * 7, label: '7 days' },
  { hours: 24 * 30, label: '30 days' },
]

// "2 hours", "7 days", "Until end of year" or "Not specified".
export function durationText(request: Pick<OpenAccessRequest, 'durationInHours' | 'durationNote'>): string {
  const hours = request.durationInHours
  if (hours === null) return request.durationNote ?? 'Not specified'

  const option = durationOptions.find(item => item.hours === hours)
  return option?.label ?? `${hours} hour${hours === 1 ? '' : 's'}`
}
