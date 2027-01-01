import { afterEach, describe, expect, it, vi } from 'vitest'
import { approveAccessRequest, createAccessRequest, getAccessRequests, getMyAccessRequests, getMyCustomers, getRequestableCustomers, rejectAccessRequest } from './accessRequests'

const request = { customerId: 7, reason: 'Investigate case', durationInHours: 8 }
const pending = { ...request, id: 4, status: 'Pending' }

afterEach(() => vi.unstubAllGlobals())

describe.each([
  {
    run: getMyAccessRequests, method: 'GET', url: '/api/access-requests/mine',
    body: undefined, result: [pending], status: 200,
  },
  {
    run: getMyCustomers, method: 'GET', url: '/api/access-requests/my-customers',
    body: undefined, result: [{ customerId: 7, accessLevel: 'FullAccess' }], status: 200,
  },
  {
    run: getRequestableCustomers, method: 'GET', url: '/api/access-requests/customers',
    body: undefined, result: [{ id: 7, companyName: 'Example' }], status: 200,
  },
  {
    run: getAccessRequests, method: 'GET', url: '/api/access-requests',
    body: undefined, result: [pending], status: 200,
  },
  {
    run: () => createAccessRequest(request), method: 'POST', url: '/api/access-requests',
    body: request, result: pending, status: 201,
  },
  {
    run: () => approveAccessRequest(4), method: 'POST', url: '/api/access-requests/4/approve',
    body: { accessLevel: 'ReadOnly' }, result: null, status: 204,
  },
  {
    run: () => approveAccessRequest(4, 'FullAccess'), method: 'POST', url: '/api/access-requests/4/approve',
    body: { accessLevel: 'FullAccess' }, result: null, status: 204,
  },
  {
    run: () => rejectAccessRequest(4), method: 'POST', url: '/api/access-requests/4/reject',
    body: undefined, result: null, status: 204,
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
