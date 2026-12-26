import { test, expect, button, field } from './fixtures'

test('Profile shows the signed-in user and role', async ({ admin, data }) => {
  await admin.goto('/account')
  await expect(admin.getByRole('heading', { name: data.accounts.Erim.name })).toBeVisible()
  await expect(admin.getByRole('main')).toContainText(data.accounts.Erim.email)
})

test('Security identifies the current session', async ({ admin }) => {
  await admin.goto('/account')
  await admin.getByRole('link', { name: 'Security' }).click()
  await expect(admin.getByText(/this session|current session/i).first()).toBeVisible()
})

for (const [title, password, repeat, message] of [
  ['short password', 'short', 'short', 'at least 12 characters'],
  ['confirmation mismatch', 'Fictional-123!', 'Fictional-456!', 'Passwords do not match'],
  ['password reuse', '', '', 'different from your current password'],
  ['incorrect current password', 'Fictional-123!', 'Fictional-123!', 'Check your current password'],
]) {
  test('Password change rejects ' + title, async ({ admin, data }) => {
    const current = data.accounts.Erim.password
    await admin.goto('/account/security')
    await field(admin, 'Current password').fill(title.startsWith('incorrect') ? 'wrong' : current)
    await field(admin, 'New password').fill(password || current)
    await field(admin, 'Repeat new password').fill(repeat || current)
    await button(admin, 'Save password').click()
    await expect(admin.getByText(message, { exact: false })).toBeVisible()
  })
}

test('A changed password works on the next sign-in', async ({ page, login, data }) => {
  await login('Stijn')
  await page.goto('/account/security')
  const password = 'New-Fictional-Code-74!'
  await field(page, 'Current password').fill(data.accounts.Stijn.password)
  await field(page, 'New password').fill(password)
  await field(page, 'Repeat new password').fill(password)
  await button(page, 'Save password').click()
  await expect(page.getByText(/Password changed\./)).toBeVisible()
  await button(page, 'Sign out').click()
  await field(page, 'Email address').fill(data.accounts.Stijn.email)
  await field(page, 'Password').fill(password)
  await button(page, 'Sign in').click()
  await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible()
})

test('Revoking other sessions leaves the current browser signed in', async ({ page, login, browser }) => {
  await login('Stijn')
  const other = await browser.newContext({ storageState: await page.context().storageState() })
  try {
    await login('Stijn')
    await page.goto('/account/security')
    await button(page, 'Sign out all other sessions').click()
    await button(page, 'Sign out other sessions').click()
    await expect(button(page, 'Sign out all other sessions')).toHaveCount(0)
    await page.reload()
    await expect(page.getByText(/This session/)).toBeVisible()
    const previous = await other.newPage()
    await previous.goto(new URL('/account', page.url()).href)
    await expect(button(previous, 'Sign in')).toBeVisible()
  } finally {
    await other.close()
  }
})
