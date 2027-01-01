import { test as base, expect, type Page } from '@playwright/test'
import { randomInt } from 'node:crypto'

type Account = { name: string; email: string; password: string; code: string | null; wrong: string | null }
type User = 'Erim' | 'Nazih' | 'Boran' | 'Yannick' | 'Stijn' | 'Mesto'
type Seed = { accounts: Record<User, Account>; active: number; other: number; closed: number }
type Fixtures = {
  scenario: 'default' | 'pending' | 'readonly'
  data: Seed
  login: (user?: User) => Promise<void>
  admin: Page
}

export const test = base.extend<Fixtures>({
  scenario: ['default', { option: true }],
  data: async ({ request, scenario }, use) => {
    const response = await request.post('http://127.0.0.1:3412/reset/' + scenario, {
      headers: { 'X-Test-Key': process.env.E2E_KEY! },
    })
    await expect(response).toBeOK()
    await use(await response.json())
  },
  extraHTTPHeaders: async ({}, use) => {
    await use({ 'X-Test-Remote-Ip': '198.18.' + randomInt(256) + '.' + randomInt(256) })
  },
  login: async ({ page, data }, use) => {
    await use(async (user = 'Erim') => {
      await page.context().clearCookies()
      const { email, password, code } = data.accounts[user]
      const response = await page.request.post('/api/auth/login', { data: { email, password } })
      await expect(response).toBeOK()
      if (code) await expect(await page.request.post('/api/auth/mfa/verify', { data: { code } })).toBeOK()
    })
  },
  admin: async ({ page, login }, use) => {
    await login()
    await use(page)
  },
})

export { expect }
export const button = (page: Page, name: string | RegExp) => page.getByRole('button', { name, exact: true })
export const openMenu = (page: Page) => button(page, /^More actions for CASE-/).click()
export const row = (page: Page, text: string) => page.getByRole('row').filter({ hasText: text })
export const field = (page: Page, name: string) => page.getByLabel(name, { exact: true })
export const caseReference = (id: number) => 'CASE-' + String(id).padStart(4, '0')
export const createCase = async (page: Page, customer: string, title: string, priority: string) => {
  await page.goto('/cases')
  await button(page, 'New case').click()
  await page.getByRole('dialog').getByLabel('Customer').selectOption({ label: customer })
  await field(page, 'Title').fill(title)
  await field(page, 'Priority (sets the SLA)').selectOption({ label: priority })
  await button(page, 'Create case').click()
  await expect(page.getByRole('status')).toContainText('was created for ' + customer)
}

export function day(offset: number) {
  const date = new Date()
  date.setDate(date.getDate() + offset)
  return [date.getFullYear(), date.getMonth() + 1, date.getDate()].map(part => String(part).padStart(2, '0')).join('-')
}
