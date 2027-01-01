import { expect, it } from 'vitest'
import { formatCompact, formatDate, formatDateTime, formatDay, formatMinutes, formatNumber, formatPercentage, formatPeriodRange } from './format'

it('groups full numbers and rounds abbreviated totals', () => {
  expect(formatNumber(1234567)).toBe('1,234,567')
  expect(formatCompact(12600)).toBe('12.6K')
  expect(formatCompact(1234567)).toBe('1.2M')
})

it.each([
  [null, 'Not available'],
  [0, '0.0%'],
  [42.76, '42.8%'],
] as const)('formats percentage %s', (value, expected) => {
  expect(formatPercentage(value)).toBe(expected)
})

it.each([
  [null, 'Not available'],
  [0, '0 min'],
  [59.4, '59 min'],
  [59.5, '1 h 0 min'],
  [125, '2 h 5 min'],
] as const)('formats %s minutes', (value, expected) => {
  expect(formatMinutes(value)).toBe(expected)
})

it('uses the UTC date across midnight', () => {
  expect(formatDay('2026-01-02')).toBe('2 Jan')
  expect(formatDate('2026-01-01T01:00:00+02:00')).toBe('31 Dec 2025')
  expect(formatDateTime('2026-01-01T01:00:00+02:00')).toMatch(/^31 Dec 2025,? 23:00 UTC$/)
})

it('excludes the end boundary even in a leap year', () => {
  expect(formatPeriodRange('2024-02-01', '2024-03-01')).toBe('1 Feb 2024 – 29 Feb 2024 (UTC)')
})
