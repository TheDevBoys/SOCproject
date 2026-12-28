import { test, expect, row } from './fixtures'

test('Dashboard totals include open work only', async ({ admin }) => {
  await admin.goto('/dashboard')
  await expect(admin.getByRole('main')).toContainText(/Open Alerts\s*2\s*2 received/)
  await expect(admin.getByRole('main')).toContainText(/Open Cases\s*2\s*0 waiting/)
})

test('Dashboard links open the selected case', async ({ admin, data }) => {
  await admin.goto('/dashboard')
  await row(admin, 'Alpha phishing').getByRole('link').click()
  await expect(admin).toHaveURL('/cases/' + data.active)
  await expect(admin.getByRole('heading', { name: 'Alpha phishing' })).toBeVisible()
})

test('An analyst sees only assigned customers on the dashboard', async ({ page, login }) => {
  await login('Boran')
  await page.goto('/dashboard')
  await expect(row(page, 'Alpha phishing')).toBeVisible()
  await expect(page.getByRole('main')).not.toContainText('Beta incident')
})

test('Dashboard does not include closed cases in the risk list', async ({ admin }) => {
  await admin.goto('/dashboard')
  await expect(row(admin, 'Beta incident')).toBeVisible()
  await expect(row(admin, 'Alpha resolved')).toHaveCount(0)
})
