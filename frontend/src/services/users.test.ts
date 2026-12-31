import { afterEach, describe, expect, it, vi } from 'vitest'
import { deleteUser, getUsers, resetUserMfa, setUserStatus, updateUser } from './users'

const profile = { name: 'Alex', email: 'alex@example.org' }
const users = [{ id: 'u1', ...profile }]
const request = { reason: 'Device lost', identityVerified: true, administratorCode: '012345' }
const reset = () => resetUserMfa('u1', request)

function respond(status: number, data?: unknown) {
  const fetchMock = vi.fn(async (_url: string, _options: RequestInit) =>
    new Response(data ? JSON.stringify(data) : null, { status, statusText: 'Forbidden' }))
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

afterEach(() => vi.unstubAllGlobals())

describe.each([
  { run: getUsers, path: '', method: 'GET', data: users, result: users, fallback: 'Failed to fetch users: 403 Forbidden' },
  { run: () => deleteUser('u1'), path: '/u1', method: 'DELETE', fallback: 'Could not delete user (403).' },
  { run: () => updateUser('u1', profile), path: '/u1', method: 'PUT', body: profile, fallback: 'Could not update user (403).' },
  { run: () => setUserStatus('u1', 'Inactive'), path: '/u1/status', method: 'PUT', body: { status: 'Inactive' },
    fallback: 'Could not update user (403).' },
  { run: reset, path: '/u1/reset-mfa', method: 'POST', body: request, data: { message: 'Reset complete' },
    result: 'Reset complete', fallback: 'Could not reset MFA (403).' },
])('$method /users$path', ({ run, path, method, body, data, result, fallback }) => {
  it('sends the session and returns the successful result', async () => {
    const fetchMock = respond(data ? 200 : 204, data)
    await expect(run()).resolves.toEqual(result)
    const [url, options] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/users' + path)
    expect(options.method ?? 'GET').toBe(method)
    expect(options.credentials).toBe('include')
    expect(options.body).toBe(JSON.stringify(body))
  })

  if (method !== 'GET') {
    it('explains why the change was refused', async () => {
      respond(400, { message: 'Change refused' })
      await expect(run()).rejects.toThrow('Change refused')
    })
  }

  it('explains an empty error response', async () => {
    respond(403)
    await expect(run()).rejects.toThrow(fallback)
  })

  it('propagates network errors', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Offline')))
    await expect(run()).rejects.toThrow('Offline')
  })
})

it('confirms an MFA reset without a response body', async () => {
  respond(204)
  await expect(reset()).resolves.toBe('MFA has been reset.')
})

it('explains throttling during MFA reset', async () => {
  respond(429)
  await expect(reset()).rejects.toThrow('Too many attempts. Wait a few minutes and try again.')
})
