// Figures and SLA times change on the server, so open pages reload every minute.
export const refreshMs = 60_000

// The backend stores times in UTC but sends them without a "Z" (EF does not keep the time zone).
// Without the Z, the browser would read them as local time. This adds it when it is missing.
export function parseApiDate(value: string): number {
  const hasZone = /(Z|[+-]\d{2}:\d{2})$/.test(value)
  return Date.parse(hasZone ? value : `${value}Z`)
}

export function startOfDay(day: string): string {
  return new Date(`${day}T00:00:00`).toISOString()
}

export function endOfDay(day: string): string {
  return new Date(`${day}T23:59:59.999`).toISOString()
}

// "10:15" for today, otherwise "3 Dec 10:15".
export function formatShortDateTime(value: string, now = Date.now()): string {
  const date = new Date(parseApiDate(value))
  const time = date.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })

  if (date.toDateString() === new Date(now).toDateString()) {
    return time
  }

  return `${date.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })} ${time}`
}

// "3 Dec 2026, 10:15"
export function formatFullDateTime(value: string): string {
  return new Date(parseApiDate(value)).toLocaleString('en-GB', { dateStyle: 'medium', timeStyle: 'short' })
}

// How long ago something happened: "12 min ago", "3 h 12 min ago" or "2 d 5 h ago".
// Minutes matter during the first day, because alerts must be handled quickly. After that, days are easier to read.
export function formatAge(value: string, now = Date.now()): string {
  const minutes = Math.max(0, Math.floor((now - parseApiDate(value)) / 60_000))
  const hours = Math.floor(minutes / 60)

  if (hours >= 24) return `${Math.floor(hours / 24)} d ${hours % 24} h ago`
  if (hours > 0) return `${hours} h ${minutes % 60} min ago`
  return `${minutes} min ago`
}
