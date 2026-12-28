import { describe, expect, it } from 'vitest'
import { countryName } from './countries'

describe('countryName', () => {
  it.each([
    ['NL', 'Netherlands'],
    ['BE', 'Belgium'],
    [null, 'Unknown location'],
    ['', 'Unknown location'],
    ['Netherlands', 'Unknown location'],
  ])('shows %s as %s', (code, name) => {
    expect(countryName(code)).toBe(name)
  })
})
