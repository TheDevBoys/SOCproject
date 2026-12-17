import { afterEach, describe, expect, it, vi } from 'vitest'
import { escalateTicket, noTicketFilters, ticketQuery } from './tickets'

afterEach(() => vi.unstubAllGlobals())

describe('ticketQuery', () => {
  it('leaves out empty filters', () => {
    expect(ticketQuery(noTicketFilters)).toBe('')
    expect(ticketQuery({ ...noTicketFilters, customerId: '4', priority: 'High' })).toBe('?customerId=4&priority=High')
  })

  it('includes the whole first and last day in the time zone of the user', () => {
    const params = new URLSearchParams(ticketQuery({ ...noTicketFilters, from: '2026-12-10', to: '2026-12-11' }))

    expect(new Date(params.get('from')!)).toEqual(new Date(2026, 11, 10, 0, 0, 0, 0))
    expect(new Date(params.get('to')!)).toEqual(new Date(2026, 11, 11, 23, 59, 59, 999))
  })
})

describe('escalateTicket', () => {
  it('sends the reason to the backend', async () => {
    const fetchMock = vi.fn(async () => new Response('{"id":4,"tier":2}', { status: 200 }))
    vi.stubGlobal('fetch', fetchMock)

    await expect(escalateTicket(4, 'Needs Tier 2')).resolves.toEqual({ id: 4, tier: 2 })
    expect(fetchMock).toHaveBeenCalledWith('/api/tickets/4/escalate', expect.objectContaining({
      method: 'PATCH', body: '{"reason":"Needs Tier 2"}',
    }))
  })
})
