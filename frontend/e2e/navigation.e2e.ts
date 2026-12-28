import { test, expect, button } from './fixtures'

for (const [path, name, permission] of [
  ['/users-roles', 'Users & roles', 'user.read'],
  ['/customer-access', 'Customer access', 'role.manage'],
  ['/audit-log', 'Audit log', 'audit.read'],
  ['/retention-policy', 'Retention policy', 'retention.read'],
]) {
  test('Customer cannot reach ' + name + ' by menu or URL', async ({ page, login }) => {
    await login('Mesto')
    await page.goto(path)
    await expect(page.getByRole('main')).toContainText("don't have access")
    await expect(page.getByRole('code')).toHaveText(permission)
    await expect(page.getByRole('navigation').getByRole('link', { name })).toHaveCount(0)
    await page.getByRole('link', { name: 'Go to the dashboard' }).click()
    await expect(page).toHaveURL(/\/dashboard$/)
  })
}

test('The homepage redirects to the login page on the server', async ({ request }) => {
  const response = await request.get('/', { maxRedirects: 0 })
  expect(response.status()).toBe(307)
  expect(response.headers().location).toBe('/login')
})

test('Collapsed navigation still opens the account page', async ({ admin }) => {
  await admin.goto('/dashboard')
  await button(admin, 'Collapse menu').click()
  await expect(button(admin, 'Expand menu')).toBeVisible()
  await admin.getByRole('link', { name: 'My account' }).click()
  await expect(admin.getByRole('heading', { name: 'General information' })).toBeVisible()
})
