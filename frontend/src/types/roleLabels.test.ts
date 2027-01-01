import { expect, it } from 'vitest'
import { roleLabel } from './roleLabels'

it.each([
  ['Tier1', undefined, 'Tier 1 analyst'],
  ['Tier2', 'Tier2', 'Tier 2 analyst'],
  ['Tier3', '', 'Tier 3 analyst'],
  ['AccountManager', undefined, 'Account manager'],
  ['ForensicAnalyst', undefined, 'Forensic analyst'],
  ['Tier1', 'First line', 'First line'],
  ['Custom', undefined, 'Custom'],
  ['constructor', undefined, 'constructor'],
])('displays %s with display name %s', (role, displayName, expected) => {
  expect(roleLabel(role, displayName)).toBe(expected)
})
