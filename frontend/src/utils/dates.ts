// The backend stores times in UTC but sends them without a "Z" (EF does not keep the time zone).
// Without the Z, the browser would read them as local time. This adds it when it is missing.
export function parseApiDate(value: string): number {
  const hasZone = /(Z|[+-]\d{2}:\d{2})$/.test(value)
  return Date.parse(hasZone ? value : `${value}Z`)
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
