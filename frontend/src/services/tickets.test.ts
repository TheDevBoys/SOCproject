import { afterEach, describe, expect, it, vi } from 'vitest'
import { createIncidentReport, escalateTicket, handoverTicket, incidentReportUrl, noTicketFilters, ticketPdfUrl, ticketQuery, ticketsExportUrl } from './tickets'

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

describe('handoverTicket', () => {
  it('sends the recipient, explanation and attention points to the backend', async () => {
    const fetchMock = vi.fn(async () => new Response('{"id":7,"assignedUserId":"u-2"}', { status: 200 }))
    vi.stubGlobal('fetch', fetchMock)

    await expect(handoverTicket(7, { toUserId: 'u-2', explanation: 'Half done', attentionPoints: 'Check host X' }))
      .resolves.toEqual({ id: 7, assignedUserId: 'u-2' })
    expect(fetchMock).toHaveBeenCalledWith('/api/tickets/7/handover', expect.objectContaining({
      method: 'PATCH', body: '{"toUserId":"u-2","explanation":"Half done","attentionPoints":"Check host X"}',
    }))
  })
})

describe('export urls', () => {
  it('exports the list with the same filters as the list', () => {
    expect(ticketsExportUrl(noTicketFilters)).toBe('/api/tickets/export')
    expect(ticketsExportUrl({ ...noTicketFilters, customerId: '4', priority: 'High' })).toBe('/api/tickets/export?customerId=4&priority=High')
  })

  it('exports one case as pdf', () => {
    expect(ticketPdfUrl(12)).toBe('/api/tickets/12/export')
  })
})

describe('incident report', () => {
  it('sends the summary and recommendations to the backend', async () => {
    const fetchMock = vi.fn(async () => new Response(null, { status: 204 }))
    vi.stubGlobal('fetch', fetchMock)

    await expect(createIncidentReport(9, { summary: 'Blocked', recommendations: 'Train users' })).resolves.toBeNull()
    expect(fetchMock).toHaveBeenCalledWith('/api/tickets/9/report', expect.objectContaining({
      method: 'POST', body: '{"summary":"Blocked","recommendations":"Train users"}',
    }))
  })

  it('downloads the report as pdf', () => {
    expect(incidentReportUrl(9)).toBe('/api/tickets/9/report')
  })
})
