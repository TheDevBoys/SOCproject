import type { Page } from '@playwright/test'
import { test, expect } from './fixtures'

const severities = ['Critical', 'High', 'Medium', 'Low'] as const

function severityStyle(page: Page, severity: string) {
  return page.locator('td[data-label="Severity"]').getByText(severity, { exact: true }).first().evaluate(element => {
    const { backgroundColor, color, borderRadius, padding, fontSize, fontWeight, height } = getComputedStyle(element)
    return { backgroundColor, color, borderRadius, padding, fontSize, fontWeight, height }
  })
}

test('Severity badges look the same on the dashboard, in the cases list and in the alert queue', async ({ admin, data }) => {
  const { customerId } = await (await admin.request.get('/api/tickets/' + data.active)).json()
  for (const severity of severities) {
    await expect(await admin.request.post('/api/tickets', {
      data: { title: severity + ' badge case', severity, priority: severity, customerId },
    })).toBeOK()
    await expect(await admin.request.post('/api/alerts', {
      data: { title: severity + ' badge alert', source: 'EDR', sourceDetail: 'workstation', severity, score: 50, customerId },
    })).toBeOK()
  }

  const styles: Record<string, Record<string, unknown>> = {}
  for (const path of ['/cases', '/alert-queue', '/dashboard']) {
    await admin.goto(path)
    await expect(admin.locator('td[data-label="Severity"]').first()).toBeVisible()
    styles[path] = {}
    for (const severity of severities) styles[path][severity] = await severityStyle(admin, severity)
  }

  expect(styles['/alert-queue']).toEqual(styles['/cases'])
  expect(styles['/dashboard']).toEqual(styles['/cases'])
  expect(new Set(Object.values(styles['/cases']).map(style => JSON.stringify(style))).size).toBe(4)
})
