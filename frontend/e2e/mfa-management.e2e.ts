import { test, expect, button, field } from './fixtures'
import type { Page } from '@playwright/test'

const reason = 'Lost authenticator device'
const endpoint = '**/api/users/*/reset-mfa'

test('Yannick can reveal the setup key and retry an invalid code', async ({ page, login }) => {
  await login('Yannick')
  await page.route('**/api/auth/mfa/verify', async route => {
    expect(route.request().postDataJSON()).toEqual({ code: '012345' })
    await route.fulfill({ status: 401, json: { message: 'Invalid or expired code' } })
  })
  const setup = page.waitForResponse('**/api/auth/mfa/setup')
  await page.goto('/login/2fa-setup')
  const { secret } = await (await setup).json()
  await expect(page.getByRole('img', { name: 'QR code for setting up your authenticator app' })).toBeVisible()
  await page.getByText('Can\'t scan the QR code?').click()
  const key = page.locator('details code')
  await expect(key).toBeVisible()
  expect((await key.innerText()).replaceAll(' ', '')).toBe(secret)
  await field(page, 'Digit 1').pressSequentially('012345')
  await button(page, 'Activate 2FA').click()
  await expect(page.getByRole('main').getByRole('alert')).toContainText('Invalid or expired code')
  await expect(field(page, 'Digit 1')).toHaveValue('')
  await expect(field(page, 'Digit 1')).toBeFocused()
})

async function openReset(page: Page, name: string) {
  await page.goto('/users-roles')
  await button(page, 'Actions for ' + name).click()
  await button(page, 'Reset MFA').click()
  await expect(page.getByRole('dialog', { name: 'Reset MFA for ' + name + '?' })).toBeVisible()
}

async function review(page: Page, code: string) {
  await page.getByRole('textbox', { name: 'Reason' }).fill('  ' + reason + '  ')
  await page.getByRole('checkbox', { name: /I have verified the identity/ }).check()
  await field(page, 'Your authenticator code').fill(code)
  await button(page, 'Continue').click()
  await expect(page.getByRole('dialog').getByRole('alert')).toContainText('Are you sure?')
}

test('MFA reset requires a reason, six digits and identity verification', async ({ admin, data }) => {
  await openReset(admin, data.accounts.Boran.name)
  const description = admin.getByRole('textbox', { name: 'Reason' })
  const code = field(admin, 'Your authenticator code')
  const next = button(admin, 'Continue')
  await next.click()
  await expect(description).toBeFocused()
  await description.fill('Lost')
  await next.click()
  expect(await description.evaluate((input: HTMLTextAreaElement) => input.validity.tooShort)).toBe(true)
  await description.fill(reason)
  await next.click()
  await expect(code).toBeFocused()
  await code.fill('12345')
  await next.click()
  expect(await code.evaluate((input: HTMLInputElement) => input.validity.patternMismatch)).toBe(true)
  await code.fill(data.accounts.Erim.wrong!)
  await next.click()
  await expect(admin.getByRole('dialog').getByRole('alert')).toContainText('Confirm that you have verified the identity')
  await expect(button(admin, 'Reset MFA')).toHaveCount(0)
})

test('The API rejects an incorrect administrator code and clears the field', async ({ admin, data }) => {
  await openReset(admin, data.accounts.Boran.name)
  await review(admin, data.accounts.Erim.wrong!)
  const response = admin.waitForResponse(endpoint)
  await button(admin, 'Reset MFA').click()
  expect((await response).status()).toBe(403)
  await expect(admin.getByRole('dialog').getByRole('alert')).toContainText('The verification code is invalid or was already used.')
  await expect(field(admin, 'Your authenticator code')).toHaveValue('')
  await expect(admin.getByRole('textbox', { name: 'Reason' })).toHaveValue('  ' + reason + '  ')
})

test('Backing out and cancelling leaves MFA unchanged', async ({ admin, data }) => {
  const requests: string[] = []
  await admin.route(endpoint, route => {
    requests.push(route.request().url())
    return route.abort()
  })
  await openReset(admin, data.accounts.Boran.name)
  await review(admin, data.accounts.Erim.code!)
  await button(admin, 'Back').click()
  await button(admin, 'Cancel').click()
  await expect(admin.getByRole('dialog')).toHaveCount(0)
  expect(requests).toEqual([])
})

test('Erim confirms a reset for the selected account', async ({ admin, data }) => {
  const administratorCode = data.accounts.Erim.code!
  const target = data.accounts.Boran
  const message = 'MFA has been reset. The user must set up MFA again at the next sign-in.'
  const users = admin.waitForResponse('**/api/users')
  await openReset(admin, target.name)
  const accounts: { id: string, email: string }[] = await (await users).json()
  const user = accounts.find(account => account.email === target.email)!
  await admin.route(endpoint, async route => {
    expect(new URL(route.request().url()).pathname).toBe('/api/users/' + user.id + '/reset-mfa')
    expect(route.request().method()).toBe('POST')
    expect(route.request().postDataJSON()).toEqual({ reason, identityVerified: true, administratorCode })
    await route.fulfill({ json: { message } })
  })
  await review(admin, administratorCode)
  await button(admin, 'Reset MFA').click()
  const dialog = admin.getByRole('dialog', { name: 'MFA reset' })
  await expect(dialog).toContainText(message)
  await expect(dialog).toContainText(target.name + ' has been signed out everywhere')
  await button(admin, 'Close').click()
  await expect(dialog).toHaveCount(0)
})
