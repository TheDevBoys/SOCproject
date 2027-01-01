import { afterEach, describe, expect, it, vi } from 'vitest'
import { getSessions, revokeOtherSessions, revokeSession } from './sessions'

const sessions = [{ id: 's1', isCurrent: true }]

afterEach(() => vi.unstubAllGlobals())

describe.each([
  {
    run: getSessions, method: 'GET', url: '/api/auth/sessions',
    body: undefined, result: sessions, status: 200,
  },
  {
    run: () => revokeSession('a/b +'), method: 'DELETE', url: '/api/auth/sessions/a%2Fb%20%2B',
    body: undefined, result: null, status: 204,
  },
  {
    run: revokeOtherSessions, method: 'DELETE', url: '/api/auth/sessions/others',
    body: undefined, result: null, status: 204,
  },
])('$method $url', ({ run, method, url, body, result, status }) => {
  it('sends the request with the session and returns the result', async () => {
    const fetchMock = vi.fn(async () => new Response(status === 204 ? null : JSON.stringify(result), { status }))
    vi.stubGlobal('fetch', fetchMock)

    await expect(run()).resolves.toEqual(result)
    expect(fetchMock).toHaveBeenCalledWith(url, expect.objectContaining({
      method, credentials: 'include', body: JSON.stringify(body),
    }))
  })

  it.each([
    [400, '{"message":"Request denied."}', 'Request denied.'],
    [403, null, 'You do not have permission to do this.'],
  ] as const)('reports HTTP %d', async (status, response, message) => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(response, { status })))

    await expect(run()).rejects.toMatchObject({ status, message })
  })

  it('reports an unreachable backend', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Offline')))

    await expect(run()).rejects.toMatchObject({ status: 0, message: 'The server is not available. Try again in a moment.' })
  })
})
