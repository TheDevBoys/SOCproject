import { type Page } from '@playwright/test'
import { test, expect, button, caseReference, field } from './fixtures'

const search = async (page: Page, text: string) => {
  await field(page, 'Search alerts, cases and observables').fill(text)
  return page.getByRole('region', { name: 'Search results' })
}

test('Search opens the alert that was found', async ({ admin }) => {
  await admin.goto('/dashboard')
  const results = await search(admin, 'malware')
  await expect(results.getByRole('link')).toHaveCount(1)
  await results.getByRole('link', { name: /Alpha malware/ }).click()
  await expect(admin.getByRole('heading', { name: 'Alpha malware' })).toBeVisible()
  await expect(results).toHaveCount(0)
})

test('Search opens the case that was found', async ({ admin, data }) => {
  await admin.goto('/dashboard')
  const results = await search(admin, 'phishing')
  await expect(results.getByRole('link')).toHaveCount(1)
  await results.getByRole('link', { name: /Alpha phishing/ }).click()
  await expect(admin).toHaveURL('/cases/' + data.active)
  await expect(admin.getByRole('heading', { name: 'Alpha phishing' })).toBeVisible()
})

test('Search finds cases and alerts by their reference', async ({ admin, login, data }) => {
  await admin.goto('/dashboard')
  const results = await search(admin, 'malware')
  const links = results.getByRole('link')
  await expect(links).toContainText(/ALR-\d+/)
  const alertReference = (await links.innerText()).match(/ALR-\d+/)![0]
  await search(admin, caseReference(data.active))
  await expect(links).toHaveCount(1)
  await expect(links).toContainText('Alpha phishing')
  await search(admin, alertReference.toLowerCase())
  await expect(links).toHaveCount(1)
  await expect(links).toContainText('Alpha malware')
  await login('Mesto')
  await admin.goto('/dashboard')
  await search(admin, caseReference(data.active))
  await expect(results).toHaveText('No results for "' + caseReference(data.active) + '".')
  await search(admin, caseReference(data.other))
  await expect(links).toHaveCount(1)
  await expect(links).toContainText('Beta incident')
})

test('Search reports no results and ignores a single character', async ({ admin }) => {
  await admin.goto('/dashboard')
  const results = await search(admin, 'nothing-matches-this')
  await expect(results).toHaveText('No results for "nothing-matches-this".')
  await search(admin, 'a')
  await expect(results).toHaveCount(0)
})

test('Customers find only the cases and observables of their own organization', async ({ admin, login, data }) => {
  for (const id of [data.active, data.other]) {
    await admin.goto('/cases/' + id)
    await field(admin, 'Observable value').fill('192.0.2.43')
    await button(admin, 'Add').click()
    await expect(button(admin, 'Observables 1')).toBeVisible()
  }
  const links = (await search(admin, 'unusual activity')).getByRole('link')
  await expect(links).toHaveCount(3)
  await search(admin, '192.0.2.43')
  await expect(links).toHaveCount(2)
  await login('Mesto')
  await admin.goto('/dashboard')
  await search(admin, 'unusual activity')
  await expect(links).toHaveCount(1)
  await expect(links).toContainText('Beta incident')
  await search(admin, '192.0.2.43')
  await expect(links).toHaveCount(1)
  await expect(links).toContainText('Beta incident')
  const results = await search(admin, 'intrusion')
  await expect(results).toHaveText('No results for "intrusion".')
})

test('An analyst finds nothing from an unassigned customer', async ({ page, login }) => {
  await login('Boran')
  await page.goto('/dashboard')
  const results = await search(page, 'Beta')
  await expect(results).toHaveText('No results for "Beta".')
  await search(page, 'Alpha')
  await expect(results.getByRole('link', { name: /Alpha malware/ })).toBeVisible()
  await expect(results.getByRole('link', { name: /Alpha phishing/ })).toBeVisible()
})
