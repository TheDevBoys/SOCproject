import { readFile } from 'node:fs/promises'
import { test, expect, button, caseReference, day, field, openMenu, row } from './fixtures'

test.beforeEach(async ({ admin }) => {
  await admin.goto('/audit-log')
  await expect(row(admin, 'Login successful')).toBeVisible()
})

test('Successful sign-in is attributed to the actual user', async ({ admin, data }) => {
  const entry = row(admin, 'Login successful')
  await expect(entry).toContainText(data.accounts.Erim.name)
  await expect(entry.getByRole('cell', { name: 'Success', exact: true })).toBeVisible()
})

test('Clearing a search restores matching events', async ({ admin }) => {
  await field(admin, 'Search').fill('unknown-user-999')
  await expect(admin.getByText('No entries match these filters.')).toBeVisible()
  await field(admin, 'Search').clear()
  await expect(row(admin, 'Login successful')).toBeVisible()
})

test('Failed result filter excludes successful events', async ({ admin }) => {
  await field(admin, 'Result').selectOption({ label: 'Failure' })
  await expect(admin.getByText('No entries match these filters.')).toBeVisible()
  await expect(row(admin, 'Login successful')).toHaveCount(0)
})

test('Date filter shows only events from the chosen days', async ({ admin }) => {
  await field(admin, 'From').fill(day(0))
  await field(admin, 'Until').fill(day(0))
  await expect(field(admin, 'Period')).toHaveValue('0')
  await expect(row(admin, 'Login successful')).toBeVisible()
  await field(admin, 'From').fill('')
  await field(admin, 'Until').fill(day(-1))
  await expect(admin.getByText('No entries match these filters.')).toBeVisible()
  await field(admin, 'Period').selectOption({ label: 'Last 7 days' })
  await expect(field(admin, 'Until')).toHaveValue('')
  await expect(row(admin, 'Login successful')).toBeVisible()
})

test('Audit CSV contains sign-in event and actor', async ({ admin, data }) => {
  const download = admin.waitForEvent('download')
  await admin.getByRole('link', { name: 'Export (CSV)' }).click()
  const csv = await readFile(await (await download).path(), 'utf8')
  expect(csv).toContain('Timestamp (UTC),Actor,Category,Action')
  expect(csv).toContain(data.accounts.Erim.name)
  expect(csv).toContain('Login successful')
})

test('Case actions are logged with actor and case number', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.active)
  await button(admin, 'Escalate to Tier 2').click()
  await field(admin, 'Reason').fill('Needs deeper analysis')
  await admin.getByRole('dialog').getByRole('button', { name: 'Escalate to Tier 2' }).click()
  await button(admin, 'Assign to me').click()
  await openMenu(admin)
  await expect(button(admin, 'Unassign')).toBeVisible()
  const download = admin.waitForEvent('download')
  await admin.getByRole('link', { name: 'Export (PDF)' }).click()
  await (await download).path()
  admin.once('dialog', dialog => dialog.accept())
  await openMenu(admin)
  await button(admin, 'Close case').click()
  await button(admin, 'Create report').click()
  await admin.getByRole('textbox', { name: 'Summary' }).fill('Incident contained and verified.')
  await admin.getByRole('dialog').getByRole('button', { name: 'Create report' }).click()
  await openMenu(admin)
  await expect(admin.getByRole('link', { name: 'Report (PDF)' })).toBeVisible()
  await admin.goto('/audit-log')
  await field(admin, 'Action Type').selectOption({ label: 'Cases' })
  await expect(row(admin, 'Login successful')).toHaveCount(0)
  for (const action of ['Case escalated', 'Case assigned', 'Case exported', 'Case closed', 'Case report created']) {
    await expect(row(admin, action)).toContainText(caseReference(data.active))
    await expect(row(admin, action)).toContainText(data.accounts.Erim.name)
  }
})

test('Promoting an alert logs both the alert and the new case', async ({ admin }) => {
  await admin.goto('/alert-queue')
  await button(admin, 'Alpha malware').click()
  await button(admin, 'Promote to case').click()
  await expect(admin).toHaveURL(/\/cases\/\d+$/)
  const reference = caseReference(Number(admin.url().split('/').pop()))
  await admin.goto('/audit-log')
  await expect(row(admin, 'Alert promoted to case')).toContainText('Test Bank Alpha')
  await expect(row(admin, 'Created a new case')).toContainText(reference)
})

test('Evidence upload and download are both logged', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.active)
  await field(admin, 'Evidence file').setInputFiles({ name: 'evidence.txt', mimeType: 'text/plain', buffer: Buffer.from('Test evidence') })
  await button(admin, 'Upload file').click()
  const download = admin.waitForEvent('download')
  await admin.getByRole('link', { name: 'evidence.txt' }).click()
  await (await download).path()
  await admin.goto('/audit-log')
  for (const action of ['Evidence uploaded', 'Evidence downloaded']) {
    await expect(row(admin, action)).toContainText(caseReference(data.active) + ' / evidence.txt')
  }
})

test('User filter shows only the events of that user', async ({ admin, login, data }) => {
  const session = await admin.context().cookies()
  await login('Boran')
  await admin.context().clearCookies()
  await admin.context().addCookies(session)
  await admin.reload()
  await expect(row(admin, 'Login successful')).toHaveCount(2)
  await field(admin, 'User').selectOption({ label: data.accounts.Boran.name })
  await expect(row(admin, 'Login successful')).toHaveCount(1)
  await expect(row(admin, 'Login successful')).toContainText(data.accounts.Boran.name)
})

test('Customer filter shows only the events of that customer', async ({ admin, data }) => {
  for (const id of [data.active, data.other]) {
    await expect(await admin.request.get('/api/tickets/' + id + '/export')).toBeOK()
  }
  await admin.reload()
  await expect(row(admin, 'Case exported')).toHaveCount(2)
  await field(admin, 'Customer').selectOption({ label: 'Test Care Beta' })
  await expect(row(admin, 'Case exported')).toHaveCount(1)
  await expect(row(admin, 'Case exported')).toContainText(caseReference(data.other))
})
