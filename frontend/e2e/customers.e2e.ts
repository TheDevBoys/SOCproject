import { test, expect, button, createCase, field, row } from './fixtures'

test.beforeEach(async ({ admin }) => {
  await admin.goto('/customers')
  await expect(button(admin, 'Test Bank Alpha')).toBeVisible()
})

test('Customer search narrows the list', async ({ admin }) => {
  await field(admin, 'Search customers').fill('Care Beta')
  await expect(button(admin, 'Test Bank Alpha')).toHaveCount(0)
  await expect(button(admin, 'Test Care Beta')).toBeVisible()
})

test('New customer requires a name and a valid email address', async ({ admin }) => {
  await button(admin, 'Add customer').click()
  await field(admin, 'Contact email').fill('not-an-email')
  await button(admin, 'Save').click()
  await expect(admin.getByText('Name is required.')).toBeVisible()
  await expect(admin.getByText('Enter a valid email address.')).toBeVisible()
})

test('New customer is available after reload', async ({ admin }) => {
  await button(admin, 'Add customer').click()
  await field(admin, 'Name').fill('Screen Test Ltd')
  await field(admin, 'Contact email').fill('contact@example.test')
  await button(admin, 'Save').click()
  await expect(admin.getByText('Screen Test Ltd was added.')).toBeVisible()
  await admin.reload()
  await expect(row(admin, 'Screen Test Ltd')).toBeVisible()
})

test('Customer contact changes persist', async ({ admin }) => {
  await button(admin, 'Test Bank Alpha').click()
  await field(admin, 'Contact email').fill('alpha@example.test')
  await button(admin, 'Save').click()
  await expect(admin.getByText('Test Bank Alpha was saved.')).toBeVisible()
  await admin.reload()
  await button(admin, 'Test Bank Alpha').click()
  await expect(field(admin, 'Contact email')).toHaveValue('alpha@example.test')
})

test('Customers does not offer database isolation that is not implemented', async ({ admin }) => {
  await expect(admin.getByText('All customers share one database', { exact: false })).toBeVisible()
  await expect(admin.getByText(/own schema|own database|row-level security/i)).toHaveCount(0)
})

test('Customer-specific SLA response time persists', async ({ admin }) => {
  const critical = field(admin, 'Critical response time in minutes')
  await expect(critical).toHaveValue('15')
  await critical.fill('20')
  await button(admin, 'Save SLA settings').click()
  await expect(admin.getByText(/SLA settings saved/)).toBeVisible()
  await admin.reload()
  await expect(critical).toHaveValue('20')
})

test('New cases use the SLA of their own customer', async ({ admin }) => {
  const critical = field(admin, 'Critical response time in minutes')
  await expect(critical).toHaveValue('15')
  await critical.fill('120')
  await button(admin, 'Save SLA settings').click()
  await expect(admin.getByText(/SLA settings saved/)).toBeVisible()
  await createCase(admin, 'Test Bank Alpha', 'Adjusted SLA', 'Critical')
  await createCase(admin, 'Test Care Beta', 'Default SLA', 'Critical')
  await expect(row(admin, 'Adjusted SLA')).toContainText('01:59:')
  await expect(row(admin, 'Default SLA')).toContainText('00:14:')
})
