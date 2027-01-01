import { afterEach, describe, expect, it, vi } from 'vitest'
import { acceptInvitation, inviteUser, validateInvitation } from './invitation'

const invite = { email: 'alex@example.org', name: 'Alex', role: 'Customer', customerId: 7 }
const acceptance = { token: 'a+b&c', password: 'x'.repeat(12) }
const expiresAt = '2030-01-01T00:00:00Z'

afterEach(() => vi.unstubAllGlobals())

describe.each([
  {
    run: () => inviteUser(invite), method: 'POST', url: '/api/invitations',
    body: invite, result: { message: 'Sent', invitationId: 'i1', expiresAt }, status: 201,
  },
  {
    run: () => validateInvitation(acceptance.token), method: 'GET', url: '/api/invitations/validate?token=a%2Bb%26c',
    body: undefined, result: { valid: true, name: invite.name, email: invite.email, expiresAt }, status: 200,
  },
  {
    run: () => acceptInvitation(acceptance), method: 'POST', url: '/api/invitations/accept',
    body: acceptance, result: { message: 'Activated' }, status: 200,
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
