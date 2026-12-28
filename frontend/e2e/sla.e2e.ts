import { test, expect, button, createCase, row } from './fixtures'

test.beforeEach(async ({ admin }) => {
  await createCase(admin, 'Test Care Beta', 'Ransomware report', 'High')
  await admin.getByRole('status').getByRole('link').click()
  await expect(admin.getByText('SLA: response time · On track')).toBeVisible()
})

test('Picking up a new case starts the resolution time', async ({ admin }) => {
  await button(admin, 'Assign to me').click()
  await expect(admin.getByText('SLA: resolution time · On track')).toBeVisible()
  await admin.goto('/cases')
  await expect(row(admin, 'Ransomware report')).toContainText('Open')
  await expect(row(admin, 'Ransomware report')).toContainText('On track')
})

test('Waiting on the customer pauses the SLA until the case reopens', async ({ admin }) => {
  await button(admin, 'Assign to me').click()
  await expect(admin.getByText('SLA: resolution time · On track')).toBeVisible()
  const status = admin.getByRole('combobox', { name: /Change status/ })
  admin.once('dialog', dialog => dialog.accept('Awaiting host logs'))
  await status.selectOption({ label: 'Waiting' })
  await expect(admin.getByText('SLA: resolution time · Paused')).toBeVisible()
  await status.selectOption({ label: 'Open' })
  await expect(admin.getByText('SLA: resolution time · On track')).toBeVisible()
})

test('Resolving a case in time marks the SLA as met', async ({ admin }) => {
  await button(admin, 'Assign to me').click()
  await admin.getByRole('combobox', { name: /Change status/ }).selectOption({ label: 'Resolved' })
  await expect(admin.getByText('SLA: resolution time · Met')).toBeVisible()
})

test('An unanswered case becomes at risk and then breaches its response time', async ({ admin }) => {
  await admin.clock.install()
  await admin.reload()
  await expect(admin.getByText('SLA: response time · On track')).toBeVisible()
  await admin.clock.fastForward('25:00')
  await expect(admin.getByText('SLA: response time · At risk')).toBeVisible()
  await admin.clock.fastForward('10:00')
  await expect(admin.getByText('SLA: response time · Breached')).toBeVisible()
})
