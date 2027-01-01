import { test, expect, button, field } from './fixtures'
import type { Page } from '@playwright/test'

const token = 'invitation+test/='
const password = 'x'.repeat(12)
const endpoint = '**/api/invitations/accept'

const invitation = { valid: true, name: 'Alex', email: 'alex@example.test', expiresAt: '2035-01-01T00:00:00Z' }
const expired = 'The invitation is invalid, expired or already used.'

async function openInvitation(page: Page, status = 200) {
  await page.route('**/api/invitations/validate?*', async route => {
    expect(route.request().method()).toBe('GET')
    expect(new URL(route.request().url()).searchParams.get('token')).toBe(token)
    await route.fulfill({ status, json: status === 200 ? invitation : { message: status === 400 ? expired : 'Unavailable' } })
  })
  await page.goto('/invite/accept?token=' + encodeURIComponent(token))
}

test('An incomplete invitation cannot activate an account', async ({ page }) => {
  await page.goto('/invite/accept')
  await expect(page.getByRole('main').getByRole('alert')).toContainText('This invitation link is incomplete.')
  await expect(button(page, 'Activate account')).toHaveCount(0)
})

test('A valid invitation identifies the account', async ({ page }) => {
  await openInvitation(page)
  await expect(page.getByText('Welcome, Alex.')).toBeVisible()
  await expect(page.getByText(invitation.email, { exact: true })).toBeVisible()
  await expect(field(page, 'Password')).toBeEditable()
})

test('An expired invitation requires a new invitation', async ({ page }) => {
  await openInvitation(page, 400)
  await expect(page.getByRole('main').getByRole('alert')).toHaveText(expired)
  await expect(button(page, 'Activate account')).toHaveCount(0)
})

test('A failed invitation check can be retried', async ({ page }) => {
  await openInvitation(page, 503)
  await expect(page.getByRole('main').getByRole('alert')).toContainText('Could not check your invitation.')
  await page.route('**/api/invitations/validate?*', route => route.fulfill({ json: invitation }))
  await button(page, 'Try again').click()
  await expect(field(page, 'Password')).toBeEditable()
})

async function submit(page: Page, value = password, confirmation = value) {
  await field(page, 'Password').fill(value)
  await field(page, 'Confirm password').fill(confirmation)
  await button(page, 'Activate account').click()
}

test('A short invitation password is blocked before submission', async ({ page }) => {
  await page.route(endpoint, route => route.abort())
  await openInvitation(page)
  await submit(page, password.slice(1))
  await expect(field(page, 'Password')).toBeFocused()
  expect(await field(page, 'Password').evaluate((input: HTMLInputElement) => input.validity.tooShort)).toBe(true)
})

test('Mismatched invitation passwords show a validation error', async ({ page }) => {
  await page.route(endpoint, route => route.abort())
  await openInvitation(page)
  await submit(page, password, password + 'x')
  await expect(page.getByRole('main').getByRole('alert')).toHaveText('The passwords do not match.')
})

test('Activation returns the invited user to sign in', async ({ page }) => {
  await page.route(endpoint, async route => {
    expect(route.request().method()).toBe('POST')
    expect(route.request().postDataJSON()).toEqual({ token, password })
    await route.fulfill({ json: { message: 'Account activated.' } })
  })
  await openInvitation(page)
  await submit(page)
  await expect(page).toHaveURL(/\/login$/)
  await expect(button(page, 'Sign in')).toBeVisible()
})

test('An invitation server error allows another attempt', async ({ page }) => {
  const message = 'Service unavailable. Try again later.'
  await page.route(endpoint, route => route.fulfill({ status: 503, json: { message } }))
  await openInvitation(page)
  await submit(page)
  await expect(page.getByRole('main').getByRole('alert')).toHaveText(message)
  await expect(button(page, 'Activate account')).toBeEnabled()
})
