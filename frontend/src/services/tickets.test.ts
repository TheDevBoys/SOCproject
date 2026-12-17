import { describe, expect, it } from 'vitest'
import { noTicketFilters, ticketQuery } from './tickets'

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
