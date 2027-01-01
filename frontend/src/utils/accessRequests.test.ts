import { expect, it } from 'vitest'
import { canRequestAccess, durationOptions, durationText } from './accessRequests'

it.each([
  ['Customer', false],
  ['Superuser', false],
  ['Tier1', true],
  ['Engineer', true],
] as const)('checks whether %s can request access', (role, expected) => {
  expect(canRequestAccess(role)).toBe(expected)
})

it('offers the supported durations in ascending order', () => {
  expect(durationOptions.map(option => option.hours)).toEqual([2, 8, 24, 48, 168, 720])
})

it.each([
  [null, null, 'Not specified'],
  [null, 'Until Friday', 'Until Friday'],
  [1, null, '1 hour'],
  [3, null, '3 hours'],
  [8, 'Until Friday', '8 hours'],
  [24, null, '1 day'],
  [48, null, '2 days'],
  [168, null, '7 days'],
  [720, null, '30 days'],
] as const)('formats %s hours with note %s', (durationInHours, durationNote, expected) => {
  expect(durationText({ durationInHours, durationNote })).toBe(expected)
})
