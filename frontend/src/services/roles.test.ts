import { afterEach, expect, it, vi } from 'vitest'
import { roleRequest } from './roles'

const role = { name: 'Analyst', permissions: ['case.read'] }
const catalog = { roles: [role], permissions: [] }

afterEach(() => vi.unstubAllGlobals())

it.each([
  { run: () => roleRequest(), method: 'GET', path: '', status: 200, result: catalog },
  { run: () => roleRequest('/users/u1'), method: 'GET', path: '/users/u1', status: 200, result: role },
  { run: () => roleRequest('', 'POST', role), method: 'POST', path: '', status: 201, body: role },
  { run: () => roleRequest('/permissions', 'PUT', role), method: 'PUT', path: '/permissions', status: 204, body: role },
  { run: () => roleRequest('/Analyst', 'DELETE'), method: 'DELETE', path: '/Analyst', status: 204 },
])('$method /roles$path handles HTTP $status', async ({ run, method, path, status, result, body }) => {
  const fetchMock = vi.fn(async () => new Response(result ? JSON.stringify(result) : null, { status }))
  vi.stubGlobal('fetch', fetchMock)

  await expect(run()).resolves.toEqual(result)
  expect(fetchMock).toHaveBeenCalledWith('/api/roles' + path, expect.objectContaining({
    method, cache: 'no-store', body: JSON.stringify(body),
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
  }))
})

it.each([
  [409, '{"message":"Name in use"}', 'Name in use'],
  [403, null, 'Access settings request failed (403).'],
] as const)('reports HTTP %d when creating roles', async (status, body, message) => {
  vi.stubGlobal('fetch', vi.fn(async () => new Response(body, { status })))
  await expect(roleRequest('', 'POST', role)).rejects.toThrow(message)
})

it('propagates a network failure loading roles', async () => {
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Offline')))
  await expect(roleRequest()).rejects.toThrow('Offline')
})
