import type { Report, ReportFilter } from '../types/reports'

const errorMessages: Record<number, string> = {
  400: 'The selected report filters are not valid.',
  401: 'Your session has expired. Sign in again to view reports.',
  403: 'You do not have permission to view reports.',
  404: 'The selected customer is not available. Choose another customer or show all authorized customers.',
}

export async function getReport(filter: ReportFilter, signal?: AbortSignal): Promise<Report> {
  const params = new URLSearchParams({ period: String(filter.period) })

  if (filter.customerId !== null) {
    params.set('customerId', String(filter.customerId))
  }

  const response = await fetch(`/api/reports?${params}`, {
    credentials: 'include',
    cache: 'no-store',
    signal,
  })

  if (!response.ok) {
    throw new Error(errorMessages[response.status] ?? 'Could not load the report. Try again in a moment.')
  }

  return response.json()
}

export async function recordReportExport(filter: ReportFilter): Promise<void> {
  await fetch('/api/reports/export-requests', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ period: filter.period, customerId: filter.customerId }),
  })
}
