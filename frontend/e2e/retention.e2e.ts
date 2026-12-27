import { test, expect, button, field, row } from './fixtures'

test.beforeEach(async ({ admin }) => {
  await admin.goto('/retention-policy')
  await expect(admin.getByText('No cases under legal hold.')).toBeVisible()
})

test('The audit log is kept without a time limit', async ({ admin }) => {
  await expect(row(admin, 'Audit log')).toContainText('Unlimited')
  await expect(row(admin, 'Audit log')).toContainText('Never deleted')
  await expect(admin.getByText(/to be decided|must be agreed/)).toHaveCount(0)
})

test('Dry run previews deletion without removing a closed case', async ({ admin, data }) => {
  await button(admin, 'Run dry run').click()
  await expect(admin.getByRole('region', { name: 'Dry run per data type' })).toBeVisible()
  await admin.goto('/cases/' + data.closed)
  await expect(admin.getByRole('heading', { name: 'Alpha resolved' })).toBeVisible()
})

test('Invalid case numbers cannot be placed on hold', async ({ admin }) => {
  await field(admin, 'Case number').fill('CASE-XYZ')
  await field(admin, 'Reason').fill('Review')
  await button(admin, 'Set legal hold').click()
  await expect(admin.getByText(/Enter a case number/)).toBeVisible()
})

test('A legal hold persists until explicitly lifted', async ({ admin, data }) => {
  await field(admin, 'Case number').fill('CASE-' + data.closed)
  await field(admin, 'Reason').fill('Evidence review')
  await button(admin, 'Set legal hold').click()
  await expect(button(admin, 'Lift')).toBeVisible()
  await admin.reload()
  await expect(admin.getByText(/Evidence review/)).toBeVisible()
  admin.once('dialog', dialog => dialog.accept())
  await button(admin, 'Lift').click()
  await expect(admin.getByText('No cases under legal hold.')).toBeVisible()
})

test('Customer overrides link opens customer management', async ({ admin }) => {
  await expect(row(admin, 'Test Bank Alpha')).toContainText('30 days')
  await expect(row(admin, 'Test Care Beta')).toHaveCount(0)
  await admin.getByRole('link', { name: 'Change on the Customers page' }).click()
  await expect(button(admin, 'Test Bank Alpha')).toBeVisible()
})
