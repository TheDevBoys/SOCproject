import { afterEach, describe, expect, it, vi } from 'vitest'
import { getAlerts } from './alerts'
import type { AlertFilters } from '../types/alert'

const filters: AlertFilters = {
  customerId: 'all', severity: 'all', source: 'EDR', status: 'open', from: '', to: '', search: '', sort: 'priority', page: 2,
}

function stubFetch() {
  const fetchMock = vi.fn(async (_url: string) => new Response('{"items":[],"totalCount":0,"page":1,"pageSize":50}', { status: 200 }))
  vi.stubGlobal('fetch', fetchMock)
  return () => new URL(fetchMock.mock.calls[0][0], 'http://localhost').searchParams
}

afterEach(() => vi.unstubAllGlobals())

describe('getAlerts', () => {
  it('leaves out empty filters', async () => {
    const params = stubFetch()
    await getAlerts(filters)
    expect(Object.fromEntries(params())).toEqual({ source: 'EDR', status: 'open', sort: 'priority', page: '2' })
  })

  it('includes the whole first and last day in the time zone of the user', async () => {
    const params = stubFetch()
    await getAlerts({ ...filters, from: '2026-12-10', to: '2026-12-11' })
    expect(new Date(params().get('from')!)).toEqual(new Date(2026, 11, 10, 0, 0, 0, 0))
    expect(new Date(params().get('to')!)).toEqual(new Date(2026, 11, 11, 23, 59, 59, 999))
  })
})
