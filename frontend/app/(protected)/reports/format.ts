const numberFormat = new Intl.NumberFormat('en-US')
const compactFormat = new Intl.NumberFormat('en-US', { notation: 'compact', maximumFractionDigits: 1 })
const dateFormat = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
const shortDateFormat = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', timeZone: 'UTC' })
const dateTimeFormat = new Intl.DateTimeFormat('en-GB', {
  day: 'numeric',
  month: 'short',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  timeZone: 'UTC',
})

const dayInMilliseconds = 24 * 60 * 60 * 1000

export const unavailableLabel = 'Not available'

export function formatNumber(value: number) {
  return numberFormat.format(value)
}

export function formatCompact(value: number) {
  return compactFormat.format(value)
}

export function formatPercentage(value: number | null) {
  return value === null ? unavailableLabel : `${value.toFixed(1)}%`
}

export function formatMinutes(value: number | null) {
  if (value === null) return unavailableLabel

  const minutes = Math.round(value)
  const hours = Math.floor(minutes / 60)

  return hours > 0 ? `${hours} h ${minutes % 60} min` : `${minutes} min`
}

export function formatDay(date: string) {
  return shortDateFormat.format(new Date(`${date}T00:00:00Z`))
}

export function formatDate(date: string) {
  return dateFormat.format(new Date(date))
}

export function formatDateTime(date: string) {
  return `${dateTimeFormat.format(new Date(date))} UTC`
}

export function formatPeriodRange(from: string, to: string) {
  const lastDay = new Date(new Date(to).getTime() - dayInMilliseconds).toISOString()

  return `${formatDate(from)} – ${formatDate(lastDay)} (UTC)`
}
