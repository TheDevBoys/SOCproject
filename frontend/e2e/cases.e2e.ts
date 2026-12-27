import { test, expect, button, field, row } from './fixtures'

test('Create a case for the selected customer', async ({ admin }) => {
  await admin.goto('/cases')
  await button(admin, 'New case').click()
  const dialog = admin.getByRole('dialog')
  await dialog.getByLabel('Customer').selectOption({ label: 'Test Care Beta' })
  await field(admin, 'Title').fill('Suspicious attachment')
  await field(admin, 'Description').fill('Check attachment')
  await button(admin, 'Create case').click()
  await expect(admin.getByText(/was created for Test Care Beta/)).toBeVisible()
  await admin.reload()
  await expect(row(admin, 'Suspicious attachment')).toContainText('Test Care Beta')
})

for (const [name, value] of [['Customer', 'Test Bank Alpha'], ['Priority', 'Medium']]) {
  test(name + ' filter can be applied and cleared', async ({ admin }) => {
    await admin.goto('/cases')
    await expect(row(admin, 'Beta incident')).toBeVisible()
    await field(admin, name).selectOption({ label: value })
    await expect(row(admin, 'Beta incident')).toHaveCount(0)
    await expect(row(admin, 'Alpha phishing')).toBeVisible()
    await button(admin, 'Clear filters').click()
    await expect(row(admin, 'Beta incident')).toBeVisible()
  })
}

test('Closed list excludes open cases', async ({ admin }) => {
  await admin.goto('/cases')
  await button(admin, /Resolved & closed/).click()
  await expect(row(admin, 'Alpha resolved')).toBeVisible()
  await expect(row(admin, 'Alpha phishing')).toHaveCount(0)
})

test('Picking up a case adds it to My cases', async ({ admin, data }) => {
  await admin.goto('/cases')
  await row(admin, 'Beta incident').getByRole('button', { name: 'Pick up' }).click()
  await expect(row(admin, 'Beta incident')).toContainText(data.accounts.Erim.name)
  await button(admin, /My cases/).click()
  await expect(row(admin, 'Alpha phishing')).toHaveCount(0)
  await expect(row(admin, 'Beta incident')).toBeVisible()
})

test('Escalation moves the case to Tier 2 and records the reason', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.active)
  await button(admin, 'Escalate to Tier 2').click()
  await field(admin, 'Reason').fill('Investigate lateral movement')
  await admin.getByRole('dialog').getByRole('button', { name: 'Escalate to Tier 2' }).click()
  await expect(button(admin, 'Escalate to Tier 3')).toBeVisible()
  await admin.reload()
  await button(admin, 'Timeline').click()
  await expect(admin.getByText(/Investigate lateral movement/)).toBeVisible()
})

test('Owner hands over a case to a colleague', async ({ page, login, data }) => {
  await login('Boran')
  await page.goto('/cases/' + data.active)
  await button(page, 'Hand over').click()
  await field(page, 'Hand over to').selectOption({ label: data.accounts.Erim.name + ' (Superuser)' })
  await field(page, 'Explanation').fill('Continue on next shift')
  await page.getByRole('dialog').getByRole('button', { name: 'Hand over' }).click()
  await expect(page.getByRole('region', { name: 'Properties' })).toContainText(data.accounts.Erim.name)
  await login('Erim')
  await page.goto('/cases')
  await button(page, /My cases/).click()
  await row(page, 'Alpha phishing').getByRole('link').click()
  await button(page, 'Timeline').click()
  await expect(page.getByRole('region', { name: 'Timeline' })).toContainText('Continue on next shift')
})

test('Customer sees only cases belonging to their organization', async ({ page, login }) => {
  await login('Mesto')
  await page.goto('/cases')
  await expect(row(page, 'Beta incident')).toBeVisible()
  await expect(row(page, 'Alpha phishing')).toHaveCount(0)
  await expect(button(page, 'New case')).toHaveCount(0)
})

test('Opening another customer case by URL exposes no details', async ({ page, login, data }) => {
  await login('Mesto')
  await page.goto('/cases/' + data.active)
  await expect(page.getByRole('main').getByRole('alert')).toBeVisible()
  await expect(page.getByRole('main')).not.toContainText('Alpha phishing')
  await expect(page.getByRole('main')).not.toContainText('Investigate unusual activity')
})

test('A title of only spaces does not create a case', async ({ admin }) => {
  await admin.goto('/cases')
  await expect(row(admin, 'Beta incident')).toBeVisible()
  await button(admin, 'New case').click()
  const dialog = admin.getByRole('dialog')
  await dialog.getByLabel('Customer').selectOption({ label: 'Test Care Beta' })
  await field(admin, 'Title').fill('   ')
  await button(admin, 'Create case').click()
  await expect(dialog.getByRole('alert')).toHaveText('Enter a title.')
  await button(admin, 'Cancel').click()
  await expect(button(admin, 'All open 2')).toBeVisible()
})

test('Escalation without a reason keeps the case in its tier', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.active)
  await button(admin, 'Escalate to Tier 2').click()
  const dialog = admin.getByRole('dialog')
  await field(admin, 'Reason').fill('   ')
  await dialog.getByRole('button', { name: 'Escalate to Tier 2' }).click()
  await expect(dialog.getByRole('alert')).toHaveText('Enter a reason for the escalation.')
  await admin.reload()
  await expect(button(admin, 'Escalate to Tier 2')).toBeVisible()
})

test('An escalated case waits in the queue until an analyst picks it up', async ({ admin, login, data }) => {
  await admin.goto('/cases/' + data.active)
  await button(admin, 'Escalate to Tier 2').click()
  await field(admin, 'Reason').fill('Needs deeper analysis')
  await admin.getByRole('dialog').getByRole('button', { name: 'Escalate to Tier 2' }).click()
  await expect(button(admin, 'Escalate to Tier 3')).toBeVisible()
  await login('Boran')
  await admin.goto('/cases')
  const queue = admin.getByRole('region', { name: 'Tier 2 queue' })
  await expect(queue.getByRole('listitem')).toContainText('Alpha phishing')
  await expect(queue).toContainText('escalated by ' + data.accounts.Erim.name)
  await queue.getByRole('button', { name: 'Pick up' }).click()
  await expect(queue).toContainText('No escalated cases are waiting in this queue.')
  await expect(row(admin, 'Alpha phishing')).toContainText(data.accounts.Boran.name)
})

test('Handover requires a colleague and an explanation', async ({ page, login, data }) => {
  await login('Boran')
  await page.goto('/cases/' + data.active)
  await button(page, 'Hand over').click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('button', { name: 'Hand over' }).click()
  await expect(dialog.getByText('Choose who takes over the case.')).toBeVisible()
  await expect(dialog.getByText('Enter an explanation for the handover.')).toBeVisible()
  await page.reload()
  await expect(page.getByRole('region', { name: 'Properties' })).toContainText(data.accounts.Boran.name)
})

test('A case closed in another window can no longer be escalated', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.active)
  await button(admin, 'Escalate to Tier 2').click()
  await field(admin, 'Reason').fill('Too late')
  const other = await admin.context().newPage()
  await other.goto('/cases/' + data.active)
  other.once('dialog', dialog => dialog.accept())
  await button(other, 'Close case').click()
  await expect(button(other, 'Create report')).toBeVisible()
  const dialog = admin.getByRole('dialog')
  await dialog.getByRole('button', { name: 'Escalate to Tier 2' }).click()
  await expect(dialog.getByRole('alert')).toHaveText('A resolved or closed ticket cannot be escalated.')
  await admin.goto('/cases')
  await expect(row(admin, 'Beta incident')).toBeVisible()
  await expect(row(admin, 'Alpha phishing')).toHaveCount(0)
  await button(admin, /Resolved & closed/).click()
  await expect(row(admin, 'Alpha phishing')).toContainText('Closed')
})

test.describe('Read-only analyst', () => {
  test.use({ scenario: 'readonly' })

  test('The escalation queue offers no pick up without write access', async ({ admin, login, data }) => {
    await admin.goto('/cases/' + data.active)
    await button(admin, 'Escalate to Tier 2').click()
    await field(admin, 'Reason').fill('Needs deeper analysis')
    await admin.getByRole('dialog').getByRole('button', { name: 'Escalate to Tier 2' }).click()
    await expect(button(admin, 'Escalate to Tier 3')).toBeVisible()
    await login('Boran')
    await admin.goto('/cases')
    const queue = admin.getByRole('region', { name: 'Tier 2 queue' })
    await expect(queue.getByRole('listitem')).toContainText('Alpha phishing')
    await expect(queue.getByRole('button', { name: 'Pick up' })).toHaveCount(0)
  })
})

test('Assigning a case makes the colleague its owner', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.active)
  const { name } = data.accounts.Nazih
  await admin.getByRole('combobox', { name: /^Assign CASE/ }).selectOption({ label: name + ' (Superuser)' })
  const properties = admin.getByRole('region', { name: 'Properties' })
  await expect(properties).toContainText(name)
  await admin.reload()
  await expect(properties).toContainText(name)
  await button(admin, 'Timeline').click()
  await expect(admin.getByRole('region', { name: 'Timeline' })).toContainText('Assigned to ' + name + ' (previously ' + data.accounts.Boran.name + ')')
})

test('Unassigning returns the case to the queue of its tier', async ({ page, login, data }) => {
  await login('Boran')
  await page.goto('/cases/' + data.active)
  await button(page, 'Unassign').click()
  await expect(button(page, 'Assign to me')).toBeVisible()
  await page.goto('/cases')
  await expect(row(page, 'Alpha phishing')).toContainText('Tier 1 queue')
})

test('A resolved case can be reopened', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.active)
  const status = admin.getByRole('combobox', { name: /Change status/ })
  await status.selectOption({ label: 'Resolved' })
  await expect(button(admin, /Escalate to Tier/)).toHaveCount(0)
  await status.selectOption({ label: 'Open' })
  await expect(button(admin, 'Escalate to Tier 2')).toBeEnabled()
  await admin.goto('/cases')
  await expect(row(admin, 'Alpha phishing')).toContainText('Open')
})

test('A closed case cannot be reopened', async ({ admin, data }) => {
  await admin.goto('/cases/' + data.closed)
  await expect(button(admin, 'Create report')).toBeVisible()
  await expect(admin.getByRole('combobox', { name: /Change status/ })).toHaveCount(0)
})
