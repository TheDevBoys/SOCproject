import { test, expect, button, field, row } from './fixtures'

test('An analyst can request access and see the pending request', async ({ page, login }) => {
  await login('Boran')
  await page.goto('/account/customer-access')
  await field(page, 'Customer').selectOption({ label: 'Test Care Beta' })
  await field(page, 'Reason').fill('Investigate Beta')
  await button(page, 'Send request').click()
  await expect(page.getByText(/Request for Test Care Beta sent/)).toBeVisible()
  await page.reload()
  const requests = page.getByRole('region', { name: 'My requests' })
  await expect(requests).toContainText('Investigate Beta')
  await expect(requests).toContainText('Pending')
})

test.describe('Pending request', () => {
  test.use({ scenario: 'pending' })

  test('Existing access and pending requests cannot be requested again', async ({ page, login }) => {
    await login('Boran')
    await page.goto('/account/customer-access')
    await expect(field(page, 'Customer').getByRole('option')).toHaveText(['Choose a customer', 'Test Energy Gamma'])
  })

  for (const [action, result] of [['Approve', 'Approved'], ['Reject', 'Rejected']]) {
    test(action + ' changes the request and customer visibility for the analyst', async ({ admin, login }) => {
      await admin.goto('/customer-access')
      await button(admin, action).click()
      await expect(button(admin, action)).toHaveCount(0)
      await login('Boran')
      await admin.goto('/account/customer-access')
      await expect(admin.getByRole('region', { name: 'My requests' })).toContainText(result)
      const customers = admin.getByRole('region', { name: 'My customers' })
      await expect(customers).toContainText('Test Bank Alpha')
      if (action === 'Approve') {
        await expect(customers).toContainText('Test Care Beta')
        await expect(customers).toContainText('Read only')
      } else {
        await expect(customers).not.toContainText('Test Care Beta')
      }
    })
  }
})

for (const [customer, level] of [
  ['Test Care Beta', 'Full access'], ['Test Bank Alpha', 'Read only'], ['Test Bank Alpha', 'No access'],
]) {
  test('Save ' + level + ' for ' + customer, async ({ admin, data }) => {
    await admin.goto('/customer-access')
    await button(admin, 'Edit access to ' + customer).click()
    await field(admin, 'Access to ' + customer).selectOption({ label: level })
    await button(admin, 'Save').click()
    await expect(button(admin, 'Edit access to ' + customer)).toBeVisible()
    await expect(row(admin, customer)).toContainText(level)
    await admin.reload()
    await expect(admin.getByRole('heading', { name: /Access for BoranTest/ })).toBeVisible()
    await expect(row(admin, customer)).toContainText(level)
    if (level !== 'No access') await expect(row(admin, customer)).toContainText(data.accounts.Erim.name)
  })
}

test('Search selects the intended employee', async ({ admin }) => {
  await admin.goto('/customer-access')
  await field(admin, 'Search users').fill('Yannick')
  await button(admin, /YannickTest/).click()
  await expect(admin.getByRole('heading', { name: /Access for YannickTest/ })).toBeVisible()
  await expect(row(admin, 'Test Bank Alpha')).toContainText('No access')
})
