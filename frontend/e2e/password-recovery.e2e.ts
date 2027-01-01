import { test, expect, button, field } from './fixtures'
import type { Page } from '@playwright/test'

const token = 'reset+test/='
const password = 'x'.repeat(12)
const endpoint = '**/api/auth/reset-password'

test('Known and unknown email addresses receive the same recovery message', async ({ page, data }) => {
  const message = 'If an account with this email address can reset its password, we have sent a reset link. The link expires in 15 minutes.'
  for (const email of [data.accounts.Erim.email, 'unknown@example.test']) {
    await page.goto('/forgot-password')
    await field(page, 'Email address').fill(email)
    const response = page.waitForResponse('**/api/auth/forgot-password')
    await button(page, 'Send reset link').click()
    const result = await response
    expect(result.status()).toBe(200)
    expect(result.request().postDataJSON()).toEqual({ email })
    expect(await result.json()).toEqual({ message })
    await expect(page.getByRole('heading', { name: 'Check your email' })).toBeVisible()
    await expect(page.getByText(message, { exact: true })).toBeVisible()
  }
})

async function openReset(page: Page, state = 'Valid') {
  await page.route('**/api/auth/reset-password/validate', async route => {
    expect(route.request().method()).toBe('POST')
    expect(route.request().postDataJSON()).toEqual({ token })
    await route.fulfill({ json: { state } })
  })
  await page.goto('/reset-password#token=' + encodeURIComponent(token))
}

test('A missing reset token offers a replacement link', async ({ page }) => {
  await page.goto('/reset-password')
  await expect(page.getByRole('heading', { name: 'Reset link not valid' })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Request a new link' })).toHaveAttribute('href', '/forgot-password')
})

test('A valid reset token is removed from the address bar', async ({ page }) => {
  await openReset(page)
  await expect(field(page, 'New password')).toBeEditable()
  await expect(page).toHaveURL(/\/reset-password$/)
})

for (const [state, message] of [
  ['Expired', 'This reset link has expired. Request a new one.'],
  ['Invalid', 'This reset link is invalid or has already been used.'],
]) {
  test(state + ' reset links cannot set a password', async ({ page }) => {
    await openReset(page, state)
    await expect(page.getByRole('main').getByRole('alert')).toHaveText(message)
    await expect(button(page, 'Reset password')).toHaveCount(0)
  })
}

async function submit(page: Page, value = password, confirmation = value) {
  await field(page, 'New password').fill(value)
  await field(page, 'Confirm new password').fill(confirmation)
  await button(page, 'Reset password').click()
}

test('A short reset password is blocked before submission', async ({ page }) => {
  await page.route(endpoint, route => route.abort())
  await openReset(page)
  await submit(page, password.slice(1))
  await expect(field(page, 'New password')).toBeFocused()
  expect(await field(page, 'New password').evaluate((input: HTMLInputElement) => input.validity.tooShort)).toBe(true)
})

test('Mismatched reset passwords show a validation error', async ({ page }) => {
  await page.route(endpoint, route => route.abort())
  await openReset(page)
  await submit(page, password, password + 'x')
  await expect(page.getByRole('main').getByRole('alert')).toHaveText('The passwords do not match.')
})

test('A successful reset offers sign in', async ({ page }) => {
  await page.route(endpoint, async route => {
    expect(route.request().method()).toBe('POST')
    expect(route.request().postDataJSON()).toEqual({ token, password, confirmPassword: password })
    await route.fulfill({ json: { message: 'Your password has been reset.' } })
  })
  await openReset(page)
  await submit(page)
  await expect(page.getByRole('heading', { name: 'Password changed' })).toBeVisible()
  await expect(page.getByText('Your password has been reset.')).toBeVisible()
  await expect(page.getByRole('link', { name: 'Go to sign in' })).toHaveAttribute('href', '/login')
})

test('A reset server error allows another attempt', async ({ page }) => {
  const message = 'Service unavailable. Try again later.'
  await page.route(endpoint, route => route.fulfill({ status: 503, json: { message } }))
  await openReset(page)
  await submit(page)
  await expect(page.getByRole('main').getByRole('alert')).toHaveText(message)
  await expect(button(page, 'Reset password')).toBeEnabled()
})

test('A link used after validation cannot reset the password again', async ({ page }) => {
  await page.route(endpoint, route => route.fulfill({ status: 400, json: { state: 'Invalid' } }))
  await openReset(page)
  await submit(page)
  await expect(page.getByRole('main').getByRole('alert')).toHaveText('This reset link is invalid or has already been used.')
  await expect(button(page, 'Reset password')).toHaveCount(0)
})
