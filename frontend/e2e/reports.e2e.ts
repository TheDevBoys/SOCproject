import { readFile } from 'node:fs/promises'
import { test, expect, button, caseReference, field, openMenu, row } from './fixtures'

test('Customer totals include open and closed cases', async ({ admin }) => {
  await admin.goto('/reports')
  await expect(admin.getByRole('region', { name: 'Activity per customer' }).getByRole('row', { name: /Test Bank Alpha/ }).getByRole('cell')).toHaveText(['Test Bank Alpha', '1', '2'])
})

test('Report filters restrict customer and reporting period', async ({ admin }) => {
  await admin.goto('/reports')
  await field(admin, 'Customer filter').selectOption({ label: 'Test Care Beta' })
  await expect(row(admin, 'Test Bank Alpha')).toHaveCount(0)
  const report = admin.waitForResponse(r => r.url().includes('/api/reports?period=7&') && r.ok())
  await field(admin, 'Reporting period').selectOption('7')
  await report
  await expect(admin.getByRole('strong').filter({ hasText: 'Test Care Beta' })).toBeVisible()
  await expect(row(admin, 'Test Bank Alpha')).toHaveCount(0)
})

test('CSV export respects the selected case priority', async ({ admin }) => {
  await admin.goto('/cases')
  await field(admin, 'Priority').selectOption({ label: 'High' })
  await expect(row(admin, 'Beta incident')).toBeVisible()
  await expect(row(admin, 'Alpha phishing')).toHaveCount(0)
  const download = admin.waitForEvent('download')
  await admin.getByRole('link', { name: 'Export (CSV)' }).click()
  const csv = await readFile(await (await download).path(), 'utf8')
  expect(csv).toContain('Beta incident')
  expect(csv).not.toContain('Alpha phishing')
})

test('Case export downloads a PDF', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.active)
  const download = admin.waitForEvent('download')
  await openMenu(admin)
  await admin.getByRole('link', { name: 'Export (PDF)' }).click()
  const pdf = await readFile(await (await download).path())
  expect(pdf.subarray(0, 5).toString()).toBe('%PDF-')
})

test('A closed case gets a single downloadable report', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.closed)
  await button(admin, 'Create report').click()
  await admin.getByRole('textbox', { name: 'Summary' }).fill('Incident contained and verified.')
  await admin.getByRole('dialog').getByRole('button', { name: 'Create report' }).click()
  await openMenu(admin)
  await expect(admin.getByRole('link', { name: 'Report (PDF)' })).toBeVisible()
  await admin.reload()
  await openMenu(admin)
  await expect(admin.getByRole('link', { name: 'Report (PDF)' })).toBeVisible()
  await expect(button(admin, 'Create report')).toHaveCount(0)
})

test('CSV export combines the customer and date filters', async ({ admin }) => {
  const exportCsv = async () => {
    const download = admin.waitForEvent('download')
    await admin.getByRole('link', { name: 'Export (CSV)' }).click()
    return readFile(await (await download).path(), 'utf8')
  }
  await admin.goto('/cases')
  await expect(row(admin, 'Beta incident')).toBeVisible()
  await field(admin, 'Customer').selectOption({ label: 'Test Bank Alpha' })
  await expect(row(admin, 'Beta incident')).toHaveCount(0)
  const csv = await exportCsv()
  expect(csv).toContain('Alpha phishing')
  expect(csv).toContain('Alpha resolved')
  expect(csv).not.toContain('Beta incident')
  await field(admin, 'Created until').fill('2020-01-01')
  await expect(admin.getByText('No cases in this list.')).toBeVisible()
  expect((await exportCsv()).trim().split('\n')).toEqual([expect.stringContaining('Case,Title,Customer,Status,Priority')])
})

test('A report without a summary is not created', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.closed)
  await button(admin, 'Create report').click()
  const dialog = admin.getByRole('dialog')
  await dialog.getByRole('button', { name: 'Create report' }).click()
  await expect(dialog.getByRole('alert')).toHaveText('Enter a summary for the customer.')
  await admin.reload()
  await expect(button(admin, 'Create report')).toBeVisible()
  await expect(admin.getByRole('link', { name: 'Report (PDF)' })).toHaveCount(0)
})

test('A customer downloads the report of their own closed case', async ({ admin, login, data }) => {
  await admin.goto('/cases/' + data.other)
  admin.once('dialog', dialog => dialog.accept())
  await openMenu(admin)
  await button(admin, 'Close case').click()
  await button(admin, 'Create report').click()
  await admin.getByRole('textbox', { name: 'Summary' }).fill('Incident contained and verified.')
  await admin.getByRole('dialog').getByRole('button', { name: 'Create report' }).click()
  await openMenu(admin)
  await expect(admin.getByRole('link', { name: 'Report (PDF)' })).toBeVisible()
  await login('Mesto')
  await admin.goto('/cases/' + data.other)
  const download = admin.waitForEvent('download')
  await openMenu(admin)
  await admin.getByRole('link', { name: 'Report (PDF)' }).click()
  const file = await download
  expect(file.suggestedFilename()).toBe(caseReference(data.other) + '-report.pdf')
  expect((await readFile(await file.path())).subarray(0, 5).toString()).toBe('%PDF-')
})

test('A customer cannot export a case of another customer', async ({ page, login, data }) => {
  await login('Mesto')
  await expect(await page.request.get('/api/tickets/' + data.other + '/export')).toBeOK()
  expect((await page.request.get('/api/tickets/' + data.active + '/export')).status()).toBe(404)
})
