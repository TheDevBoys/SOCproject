import { test, expect, button, row } from './fixtures'

test.use({ scenario: 'readonly' })
test.beforeEach(async ({ login }) => { await login('Boran') })

test('Read-only access lists only the assigned customer cases', async ({ page }) => {
  await page.goto('/cases')
  await expect(row(page, 'Alpha phishing')).toBeVisible()
  await expect(row(page, 'Beta incident')).toHaveCount(0)
  await expect(page.getByRole('combobox', { name: /Change status/ })).toHaveCount(0)
})

test('Read-only users cannot triage alerts in bulk', async ({ page }) => {
  await page.goto('/alert-queue')
  await expect(page.getByRole('checkbox', { name: 'Select Alpha malware' })).toBeDisabled()
  await expect(row(page, 'Beta intrusion')).toHaveCount(0)
})

test('Alert details hide actions requiring write access', async ({ page }) => {
  await page.goto('/alert-queue')
  await button(page, 'Alpha malware').click()
  await expect(page.getByRole('heading', { name: 'Alpha malware' })).toBeVisible()
  await expect(button(page, /Assign to me|Promote to case|Link to existing case|Close as false positive/)).toHaveCount(0)
})

for (const [section, controls] of [
  ['status and escalation', /Close case|Escalate to Tier|Hand over|Change status|Assign CASE/],
  ['tasks and observables', /New task|Add task|Observable value/],
  ['evidence uploads', /Evidence file|Upload file/],
] as const) {
  test('Read-only case blocks ' + section, async ({ page, data }) => {
    await page.goto('/cases/' + data.active)
    await expect(page.getByRole('heading', { name: 'Alpha phishing' })).toBeVisible()
    await expect(page.getByText('Investigate unusual activity')).toBeVisible()
    await expect(page.getByRole('main').getByLabel(controls)).toHaveCount(0)
    await expect(button(page, controls)).toHaveCount(0)
    await expect(button(page, /^More actions/)).toHaveCount(0)
    await expect(page.getByRole('link', { name: 'Export (PDF)' })).toBeVisible()
  })
}

test('Read-only access to a customer hides the edit actions', async ({ page, login }) => {
  await login('Stijn')
  await page.goto('/customers')
  await expect(row(page, 'Test Bank Alpha')).toBeVisible()
  await expect(page.getByText('You have read-only access to this customer.', { exact: true })).toBeVisible()
  await expect(page.getByLabel('Contact email')).toBeDisabled()
  await expect(button(page, /^(Save|Cancel|Deactivate customer|Save SLA settings)$/)).toHaveCount(0)
})

test('Read-only staff cannot persist a chat message', async ({ page, data }) => {
  await page.goto('/cases/' + data.active)
  const chat = page.getByRole('region', { name: 'Case chat' })
  await expect(chat).toBeVisible()
  const input = chat.getByRole('textbox', { name: 'Message' })
  if (await input.isVisible() && await input.isEditable()) {
    await input.fill('Read-only write attempt')
    const send = button(page, 'Send')
    if (await send.isEnabled()) {
      const response = page.waitForResponse(r => r.url().endsWith('/messages') && r.request().method() === 'POST')
      await send.click()
      expect.soft((await response).status()).toBe(403)
    }
  }
  await page.reload()
  await expect(chat).toBeVisible()
  await expect(chat).not.toContainText('Read-only write attempt')
})
