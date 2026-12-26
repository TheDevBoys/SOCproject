import { test, expect, button, field } from './fixtures'
import type { Page } from '@playwright/test'

async function signIn(page: Page, account: { email: string; password: string }) {
  await page.goto('/login')
  await field(page, 'Email address').fill(account.email)
  await field(page, 'Password').fill(account.password)
  await button(page, 'Sign in').click()
}

test('Invalid credentials leave the visitor on the login screen', async ({ page, data }) => {
  await signIn(page, { ...data.accounts.Erim, password: 'Invalid-password!' })
  await expect(page.getByText('Invalid email or password')).toBeVisible()
  await expect(page).toHaveURL(/\/login$/)
})

test('An account without MFA reaches its dashboard', async ({ page, data }) => {
  await signIn(page, data.accounts.Stijn)
  await expect(page.getByRole('banner')).toContainText(data.accounts.Stijn.name)
})

test('A valid second factor opens the dashboard', async ({ page, data }) => {
  await signIn(page, data.accounts.Erim)
  await field(page, 'Digit 1').pressSequentially(data.accounts.Erim.code!)
  await button(page, 'Verify').click()
  await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible()
})

test('An invalid second factor clears the code and allows retry', async ({ page, data }) => {
  await signIn(page, data.accounts.Erim)
  await field(page, 'Digit 1').pressSequentially(data.accounts.Erim.wrong!)
  await button(page, 'Verify').click()
  await expect(page.getByText(/Invalid or expired code/)).toBeVisible()
  await expect(field(page, 'Digit 1')).toHaveValue('')
})

test('First login requires authenticator setup', async ({ page, data }) => {
  await signIn(page, data.accounts.Yannick)
  await expect(button(page, 'Activate 2FA')).toBeVisible()
  await expect(page).toHaveURL(/2fa-setup$/)
})

test('An anonymous visitor cannot open a case', async ({ page, data }) => {
  await page.goto('/cases/' + data.active)
  await expect(page).toHaveURL(/\/login$/)
})

test('A verification link without a pending login returns to sign in', async ({ page, data }) => {
  await page.goto('/login/2fa')
  await expect(button(page, 'Sign in')).toBeVisible()
})

test('Signing out blocks subsequent protected navigation', async ({ admin }) => {
  await admin.goto('/dashboard')
  await button(admin, 'Sign out').click()
  await expect(admin).toHaveURL(/\/login$/)
  await admin.goto('/account')
  await expect(button(admin, 'Sign in')).toBeVisible()
})
