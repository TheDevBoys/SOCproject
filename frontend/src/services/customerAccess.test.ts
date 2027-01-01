import { afterEach, describe, expect, it, vi } from 'vitest'
import { getCustomerAccess, grantAccess, revokeAccess } from './customerAccess'

const grants = [{ id: 7, accessLevel: 'ReadOnly', expiresAt: null }]

afterEach(() => vi.unstubAllGlobals())

describe.each([
  {
    run: () => getCustomerAccess('u1'), method: 'GET', url: '/api/users/u1/customers',
    body: undefined, result: grants, status: 200,
  },
  {
    run: () => grantAccess('u1', 7), method: 'POST', url: '/api/users/u1/customers',
    body: { customerId: 7, accessLevel: 'ReadOnly' }, result: undefined, status: 204,
  },
  {
    run: () => grantAccess('u1', 7, 'FullAccess'), method: 'POST', url: '/api/users/u1/customers',
    body: { customerId: 7, accessLevel: 'FullAccess' }, result: undefined, status: 204,
  },
  {
    run: () => revokeAccess('u1', 7), method: 'DELETE', url: '/api/users/u1/customers/7',
    body: undefined, result: undefined, status: 204,
  },
])('$method $url $body', ({ run, method, url, body, result, status }) => {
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
