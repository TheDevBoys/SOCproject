import { describe, expect, it } from 'vitest'
import { formatShortDateTime, parseApiDate } from './dates'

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
