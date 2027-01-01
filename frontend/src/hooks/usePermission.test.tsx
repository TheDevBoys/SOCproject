import React from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { expect, it } from 'vitest'
import { AuthContext } from '../components/auth/AuthProvider'
import { usePermission } from './usePermission'

const user = {
  id: 'u1', name: 'Alex', email: 'alex@example.org', role: 'Tier1', roleId: 'r1', roleName: 'Tier 1 analyst',
  customerAccessCount: 0, mfaEnabled: true, permissions: ['case.read', 'user.mfa.reset'],
}

function Permission() {
  return <span>{String(usePermission('user.mfa.reset'))}</span>
}

it.each([
  { scenario: 'exact permission', current: user, allowed: true },
  { scenario: 'different permission', current: { ...user, permissions: ['user.mfa'] }, allowed: false },
  { scenario: 'no user', current: null, allowed: false },
])('checks access with $scenario', ({ current, allowed }) => {
  const value = { user: current, logout: async () => {}, refresh: async () => {} }
  const html = renderToStaticMarkup(<AuthContext.Provider value={value}><Permission /></AuthContext.Provider>)
  expect(html).toBe(`<span>${allowed}</span>`)
})
