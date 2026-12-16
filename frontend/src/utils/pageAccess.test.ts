import { describe, expect, it } from 'vitest'
import { canOpenPage, requiredPermission } from './pageAccess'

describe('requiredPermission', () => {
  it('needs the same permission for a page and its sub-pages', () => {
    expect(requiredPermission('/cases')).toBe('ticket.read')
    expect(requiredPermission('/cases/4')).toBe('ticket.read')
    expect(requiredPermission('/cases-archive')).toBeNull()
  })
})

describe('canOpenPage', () => {
  it('opens a page only with the right permission', () => {
    expect(canOpenPage('/audit-log', ['ticket.read'])).toBe(false)
    expect(canOpenPage('/audit-log', ['audit.read'])).toBe(true)
  })

  it('opens pages without a permission for every signed-in user', () => {
    expect(canOpenPage('/dashboard', [])).toBe(true)
  })
})
