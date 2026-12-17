import { describe, expect, it } from 'vitest'
import { formatAge, formatShortDateTime, parseApiDate } from './dates'

describe('parseApiDate', () => {
  it('reads times without a time zone as UTC', () => {
    const expected = Date.UTC(2026, 11, 16, 10, 15)

    expect(parseApiDate('2026-12-16T10:15:00')).toBe(expected)
    expect(parseApiDate('2026-12-16T10:15:00Z')).toBe(expected)
    expect(parseApiDate('2026-12-16T11:15:00+01:00')).toBe(expected)
  })
})

describe('formatShortDateTime', () => {
  it('shows only the time for today and adds the date for other days', () => {
    const now = new Date(2026, 11, 16, 12, 0).getTime()

    expect(formatShortDateTime(new Date(2026, 11, 16, 10, 15).toISOString(), now)).toBe('10:15')
    expect(formatShortDateTime(new Date(2026, 11, 3, 10, 15).toISOString(), now)).toBe('3 Dec 10:15')
  })
})

describe('formatAge', () => {
  const now = Date.UTC(2026, 11, 16, 12, 0)
  const ago = (minutes: number) => formatAge(new Date(now - minutes * 60_000).toISOString(), now)

  it('keeps the minutes during the first day', () => {
    expect(ago(12)).toBe('12 min ago')
    expect(ago(192)).toBe('3 h 12 min ago')
    expect(ago(24 * 60 - 1)).toBe('23 h 59 min ago')
  })

  it('shows days and hours after the first day', () => {
    expect(ago(24 * 60)).toBe('1 d 0 h ago')
    expect(ago(697 * 60 + 59)).toBe('29 d 1 h ago')
  })

  it('does not show a negative age when the clocks differ', () => {
    expect(ago(-2)).toBe('0 min ago')
  })
})
