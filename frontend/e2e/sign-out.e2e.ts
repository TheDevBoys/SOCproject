import { test, expect, button } from './fixtures'

for (const failure of ['server error', 'connection failure']) {
  test('Signing out reports a ' + failure + ' and can be retried', async ({ admin }) => {
    await admin.goto('/dashboard')
    await admin.route('**/api/auth/logout', route =>
      failure === 'server error' ? route.fulfill({ status: 503 }) : route.abort())

    await button(admin, 'Sign out').click()

    await expect(admin.getByText('Could not sign you out. You may still be signed in. Try again.')).toBeVisible()
    await expect(admin).toHaveURL(/\/dashboard$/)

    await admin.unroute('**/api/auth/logout')
    await button(admin, 'Sign out').click()
    await expect(admin).toHaveURL(/\/login$/)
    expect((await admin.request.get('/api/auth/me')).status()).toBe(401)
  })
}
