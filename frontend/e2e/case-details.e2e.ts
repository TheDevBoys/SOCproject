import { readFile } from 'node:fs/promises'
import { test, expect, field, button, openMenu } from './fixtures'

test.beforeEach(async ({ admin, data }) => {
  await admin.goto('/cases/' + data.active)
  await expect(admin.getByRole('heading', { name: 'Alpha phishing' })).toBeVisible()
})

test('Complete a task and persist its state', async ({ admin }) => {
  await field(admin, 'New task').fill('Inspect machine')
  await button(admin, 'Add task').click()
  await field(admin, 'Complete task: Inspect machine').click()
  await expect(button(admin, 'Tasks 1/1')).toBeVisible()
  await admin.reload()
  await expect(field(admin, 'Reopen task: Inspect machine')).toBeChecked()
})

test('Whitespace cannot be submitted as a task', async ({ admin }) => {
  await field(admin, 'New task').fill('   ')
  await expect(button(admin, 'Add task')).toBeDisabled()
})

test('A suspicious IP appears with its context', async ({ admin }) => {
  await field(admin, 'Observable value').fill('192.0.2.43')
  await field(admin, 'Context').fill('Suspicious endpoint')
  await button(admin, 'Add').click()
  await expect(button(admin, 'Observables 1')).toBeVisible()
  await admin.reload()
  const details = admin.getByRole('region', { name: 'Observables' })
  await expect(details).toContainText('192.0.2.43')
  await expect(details).toContainText('Suspicious endpoint')
})

test('An internal note is stored with its visibility label', async ({ admin }) => {
  await field(admin, 'Internal only').check()
  await field(admin, 'Message').fill('Internal investigation notes')
  await button(admin, 'Send').click()
  await expect(admin.getByRole('listitem').filter({ hasText: 'Internal investigation notes' })).toBeVisible()
  await admin.reload()
  await expect(admin.getByRole('listitem').filter({ hasText: 'Internal investigation notes' })).toContainText('internal')
})

test('Uploaded evidence downloads with the original content', async ({ admin }) => {
  const content = Buffer.from('Test evidence')
  await field(admin, 'Evidence file').setInputFiles({ name: 'evidence.txt', mimeType: 'text/plain', buffer: content })
  await button(admin, 'Upload file').click()
  const download = admin.waitForEvent('download')
  await admin.getByRole('link', { name: 'evidence.txt' }).click()
  const file = await download
  expect(file.suggestedFilename()).toBe('evidence.txt')
  expect(await readFile(await file.path())).toEqual(content)
})

test('A case with more than 50 linked alerts shows all of them in pages', async ({ admin, data }) => {
  const { customerId } = await (await admin.request.get('/api/tickets/' + data.active)).json()
  for (let number = 1; number <= 51; number++) {
    const created = await admin.request.post('/api/alerts', {
      data: { title: 'Linked alert', source: 'EDR', sourceDetail: 'workstation', severity: 'Low', score: 10, customerId },
    })
    await expect(created).toBeOK()
    const { id } = await created.json()
    await expect(await admin.request.patch('/api/alerts/' + id + '/link', { data: { ticketId: data.active } })).toBeOK()
  }
  await admin.reload()
  await button(admin, 'Alerts 51').click()
  const alerts = admin.getByRole('region', { name: 'Linked alerts' })
  await expect(alerts.getByRole('listitem')).toHaveCount(50)
  await expect(alerts).toContainText('Showing 1 to 50 of 51 alerts')
  await alerts.getByRole('button', { name: 'Next' }).click()
  await expect(alerts.getByRole('listitem')).toHaveCount(1)
  await expect(alerts).toContainText('Showing 51 to 51 of 51 alerts')
  await expect(alerts.getByRole('button', { name: 'Next' })).toBeDisabled()
  await alerts.getByRole('button', { name: 'Previous' }).click()
  await expect(alerts.getByRole('listitem')).toHaveCount(50)
})

test('Cancel closing keeps the case open', async ({ admin }) => {
  admin.once('dialog', dialog => dialog.dismiss())
  await openMenu(admin)
  await button(admin, 'Close case').click()
  await admin.reload()
  await openMenu(admin)
  await expect(button(admin, 'Close case')).toBeEnabled()
})

test('Confirmed closure permits reporting and disables escalation', async ({ admin }) => {
  admin.once('dialog', dialog => dialog.accept())
  await openMenu(admin)
  await button(admin, 'Close case').click()
  await expect(button(admin, 'Create report')).toBeVisible()
  await expect(button(admin, /Escalate to Tier/)).toHaveCount(0)
})

test('Waiting for the customer records a reason in the timeline', async ({ admin }) => {
  admin.once('dialog', dialog => dialog.accept('Awaiting host logs'))
  await admin.getByRole('combobox', { name: /Change status/ }).selectOption({ label: 'Waiting' })
  await expect(admin.getByText('Waiting on customer', { exact: true }).first()).toBeVisible()
  await button(admin, 'Timeline').click()
  await expect(admin.getByText(/Awaiting host logs/)).toBeVisible()
})

test('Customers see public updates but never internal notes', async ({ admin, login, data }) => {
  const path = '/cases/' + data.other
  await admin.goto(path)
  await field(admin, 'Internal only').check()
  await field(admin, 'Message').fill('Staff investigation')
  await button(admin, 'Send').click()
  const messages = admin.getByRole('region', { name: 'Case chat' }).getByRole('listitem')
  await expect(messages.filter({ hasText: 'Staff investigation' })).toBeVisible()
  await expect(field(admin, 'Message')).toHaveValue('')
  await field(admin, 'Visible to customer').check()
  await field(admin, 'Message').fill('Your incident is under review')
  await button(admin, 'Send').click()
  await expect(messages.filter({ hasText: 'Your incident is under review' })).toBeVisible()
  await login('Mesto')
  await admin.goto(path)
  await expect(admin.getByRole('banner')).toContainText(data.accounts.Mesto.name)
  await expect(messages.filter({ hasText: 'Your incident is under review' })).toBeVisible()
  await expect(admin.getByText('Staff investigation')).toHaveCount(0)
})

test('Whitespace cannot be submitted as an observable', async ({ admin }) => {
  await field(admin, 'Observable value').fill('   ')
  await expect(button(admin, 'Add')).toBeDisabled()
})

for (const [title, size, message] of [
  ['an empty file', 0, 'The file is empty. Choose a non-empty file.'],
  ['a file larger than 10 MB', 10 * 1024 * 1024 + 1, 'The file is larger than 10 MB.'],
] as const) {
  test('Evidence upload refuses ' + title, async ({ admin }) => {
    await field(admin, 'Evidence file').setInputFiles({ name: 'evidence.bin', mimeType: 'application/octet-stream', buffer: Buffer.alloc(size) })
    await expect(admin.getByRole('region', { name: 'Evidence' }).getByRole('alert')).toHaveText(message)
    await expect(button(admin, 'Upload file')).toBeDisabled()
  })
}

test('Evidence cannot be downloaded without the download permission', async ({ admin, login, data }) => {
  await field(admin, 'Evidence file').setInputFiles({ name: 'evidence.txt', mimeType: 'text/plain', buffer: Buffer.from('Test evidence') })
  await button(admin, 'Upload file').click()
  const link = admin.getByRole('link', { name: 'evidence.txt' })
  await expect(link).toBeVisible()
  const url = (await link.getAttribute('href'))!
  await login('Boran')
  await admin.goto('/cases/' + data.active)
  await expect(admin.getByRole('region', { name: 'Evidence' })).toContainText('evidence.txt')
  await expect(link).toHaveCount(0)
  expect((await admin.request.get(url)).status()).toBe(403)
})

test('A sensitive file cannot be opened with only the normal download permission', async ({ admin, login, data }) => {
  await expect(await admin.request.put('/api/roles/permissions', {
    data: { name: 'Tier2', permissions: ['ticket.read', 'ticket.update', 'evidence.download'] },
  })).toBeOK()
  for (const [name, sensitive] of [['normal.txt', false], ['secret.txt', true]] as const) {
    await field(admin, 'Evidence file').setInputFiles({ name, mimeType: 'text/plain', buffer: Buffer.from('Test evidence') })
    await field(admin, 'Sensitive').setChecked(sensitive)
    await button(admin, 'Upload file').click()
    await expect(admin.getByRole('link', { name })).toBeVisible()
    await expect(field(admin, 'Sensitive')).not.toBeChecked()
  }
  const url = (await admin.getByRole('link', { name: 'secret.txt' }).getAttribute('href'))!
  await login('Boran')
  await admin.goto('/cases/' + data.active)
  await expect(admin.getByRole('link', { name: 'normal.txt' })).toBeVisible()
  await expect(admin.getByRole('listitem').filter({ hasText: 'secret.txt' })).toContainText('Sensitive')
  await expect(admin.getByRole('link', { name: 'secret.txt' })).toHaveCount(0)
  expect((await admin.request.get(url)).status()).toBe(403)
})

test('Customer responses contain no internal messages', async ({ admin, login, data }) => {
  await admin.goto('/cases/' + data.other)
  for (const [visibility, text] of [['Internal only', 'Staff investigation'], ['Visible to customer', 'Your incident is under review']]) {
    await field(admin, visibility).check()
    await field(admin, 'Message').fill(text)
    await button(admin, 'Send').click()
    await expect(admin.getByRole('listitem').filter({ hasText: text })).toBeVisible()
    await expect(field(admin, 'Message')).toHaveValue('')
  }
  await login('Mesto')
  const messages = admin.waitForResponse(r => r.url().endsWith('/messages'))
  const history = admin.waitForResponse(r => r.url().endsWith('/history'))
  await admin.goto('/cases/' + data.other)
  expect(await (await messages).text()).not.toContain('Staff investigation')
  expect(await (await history).text()).not.toContain('Internal message posted')
  await button(admin, 'Timeline').click()
  const timeline = admin.getByRole('region', { name: 'Timeline' })
  await expect(timeline).toContainText('Message to customer posted')
  await expect(timeline).not.toContainText('Internal message posted')
})

test('Customers see an escalation without its reason', async ({ admin, login, data }) => {
  await admin.goto('/cases/' + data.other)
  await button(admin, 'Escalate to Tier 3').click()
  await field(admin, 'Reason').fill('Suspected insider at the customer')
  await admin.getByRole('dialog').getByRole('button', { name: 'Escalate to Tier 3' }).click()
  await button(admin, 'Timeline').click()
  const timeline = admin.getByRole('region', { name: 'Timeline' })
  await expect(timeline).toContainText('Escalated from tier 2 to tier 3: Suspected insider at the customer')
  await login('Mesto')
  const history = admin.waitForResponse(r => r.url().endsWith('/history'))
  await admin.goto('/cases/' + data.other)
  expect(await (await history).text()).not.toContain('Suspected insider')
  await button(admin, 'Timeline').click()
  await expect(timeline).toContainText('Escalated from tier 2 to tier 3')
  await expect(admin.getByRole('main')).not.toContainText('Suspected insider')
})

test('A customer reply reaches the SOC team', async ({ admin, login, data }) => {
  await login('Mesto')
  await admin.goto('/cases/' + data.other)
  await expect(field(admin, 'Message')).toBeVisible()
  await expect(field(admin, 'Internal only')).toHaveCount(0)
  await field(admin, 'Message').fill('   ')
  await expect(button(admin, 'Send')).toBeDisabled()
  await field(admin, 'Message').fill('The laptop is disconnected')
  await button(admin, 'Send').click()
  const reply = admin.getByRole('listitem').filter({ hasText: 'The laptop is disconnected' })
  await expect(reply).toBeVisible()
  await login('Boran')
  await admin.goto('/cases/' + data.other)
  await expect(admin.getByRole('main').getByRole('alert')).toBeVisible()
  await expect(reply).toHaveCount(0)
  await login('Nazih')
  await admin.goto('/cases/' + data.other)
  await expect(reply).toContainText(data.accounts.Mesto.name)
  await expect(reply).toContainText('visible to customer')
})
