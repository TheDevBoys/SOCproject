import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError, apiFetch } from './api'

function respond(status: number, body: string | null) {
  const fetchMock = vi.fn(async () => new Response(body, { status }))
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

afterEach(() => vi.unstubAllGlobals())

describe('apiFetch', () => {
  it('sends the session cookie and a JSON body to the backend', async () => {
    const fetchMock = respond(200, '{"id":4}')

    await expect(apiFetch('/tickets/4/status', { method: 'PATCH', body: { status: 'Open' } })).resolves.toEqual({ id: 4 })
    expect(fetchMock).toHaveBeenCalledWith('/api/tickets/4/status', expect.objectContaining({
      method: 'PATCH', credentials: 'include', headers: { 'Content-Type': 'application/json' }, body: '{"status":"Open"}',
    }))
  })

  it('lets the browser set the content type of a file upload', async () => {
    const fetchMock = respond(200, '{}')
    const form = new FormData()

    await apiFetch('/tickets/4/evidence', { method: 'POST', body: form })

    expect(fetchMock).toHaveBeenCalledWith('/api/tickets/4/evidence', expect.objectContaining({ headers: undefined, body: form }))
  })

  it('returns null for an empty response', async () => {
    respond(204, null)

    await expect(apiFetch('/retention/legal-holds/4', { method: 'DELETE' })).resolves.toBeNull()
  })

  it.each([
    [400, 'Enter a reason.', 'Enter a reason.'],
    [400, '{"message":"Email is in use."}', 'Email is in use.'],
    [400, '{"errors":{"Title":["Title is required."]}}', 'Title is required.'],
    [500, 'Internal Server Error', 'The server is not available. Try again in a moment.'],
    [503, '{"message":"The email could not be sent."}', 'The email could not be sent.'],
    [401, null, 'Your session has expired. Sign in again.'],
    [403, null, 'You do not have permission to do this.'],
    [404, null, 'This item does not exist or you do not have access to it.'],
  ])('turns HTTP %d with body %s into a readable message', async (status, body, message) => {
    respond(status, body)

    const error = await apiFetch('/tickets').catch(reason => reason)

    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({ status, message })
  })

  it('explains that the server cannot be reached', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => { throw new TypeError('Failed to fetch') }))

    await expect(apiFetch('/tickets')).rejects.toMatchObject({ status: 0, message: 'The server is not available. Try again in a moment.' })
  })
})
