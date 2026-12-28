import { test, expect, button, day, field, row } from './fixtures'

test.beforeEach(async ({ admin }) => {
  await admin.goto('/alert-queue')
  await expect(row(admin, 'Alpha malware')).toBeVisible()
  await expect(row(admin, 'Beta intrusion')).toBeVisible()
})

for (const [filter, value] of [['Customer', 'Test Bank Alpha'], ['Severity', 'High'], ['Search', 'malware']]) {
  test(filter + ' filters the alert queue', async ({ admin }) => {
    if (filter === 'Search') await field(admin, filter).fill(value)
    else await field(admin, filter).selectOption({ label: value })
    await expect(row(admin, 'Beta intrusion')).toHaveCount(0)
    await expect(row(admin, 'Alpha malware')).toBeVisible()
  })
}

test('Assigning an alert changes its owner in the queue', async ({ admin, data }) => {
  await button(admin, 'Alpha malware').click()
  await button(admin, 'Assign to me').click()
  await expect(button(admin, 'Unassign')).toBeVisible()
  await admin.goto('/alert-queue')
  await expect(row(admin, 'Alpha malware')).toContainText(data.accounts.Erim.name)
})

test('The alert SLA keeps running after assignment and stops when the alert is closed', async ({ admin }) => {
  await expect(row(admin, 'Alpha malware')).toContainText('On track')
  await button(admin, 'Alpha malware').click()
  const sla = admin.getByRole('region', { name: 'Details' }).locator('dl > div').filter({ hasText: /^SLA/ })
  await expect(sla).toContainText('On track')
  await button(admin, 'Assign to me').click()
  await expect(button(admin, 'Unassign')).toBeVisible()
  await expect(sla).toContainText('On track')
  admin.once('dialog', dialog => dialog.accept())
  await button(admin, 'Close as false positive').click()
  await expect(sla).toContainText('Met')
})

test('Observables of an alert are shown, searchable and kept in the case', async ({ admin, data }) => {
  const { customerId } = await (await admin.request.get('/api/tickets/' + data.active)).json()
  await expect(await admin.request.post('/api/alerts', {
    data: { title: 'Suspicious download', source: 'EDR', severity: 'High', customerId, observables: [{ type: 'IP address', value: '192.0.2.77' }] },
  })).toBeOK()
  await field(admin, 'Search alerts, cases and observables').fill('192.0.2.77')
  await admin.getByRole('region', { name: 'Search results' }).getByRole('link', { name: /Suspicious download/ }).click()
  await expect(admin.getByRole('region', { name: 'Observables' })).toContainText('192.0.2.77')
  await button(admin, 'Promote to case').click()
  await expect(admin).toHaveURL(/\/cases\/\d+$/)
  await button(admin, 'Observables 1').click()
  await expect(row(admin, '192.0.2.77')).toContainText('From ALR-')
})

test('Promotion opens the created case', async ({ admin }) => {
  await button(admin, 'Alpha malware').click()
  await button(admin, 'Promote to case').click()
  await expect(admin).toHaveURL(/\/cases\/\d+$/)
  await expect(admin.getByRole('heading', { name: /Alpha malware/ })).toBeVisible()
  await expect(admin.getByRole('region', { name: 'Linked alerts' })).toContainText('Alpha malware')
})

test('Linking adds the alert to an existing case', async ({ admin, data }) => {
  await button(admin, 'Alpha malware').click()
  admin.once('dialog', dialog => dialog.accept(String(data.active)))
  await button(admin, 'Link to existing case').click()
  await expect(admin.getByRole('definition').filter({ hasText: 'Linked to case' })).toBeVisible()
  await admin.goto('/cases/' + data.active)
  await expect(admin.getByRole('region', { name: 'Linked alerts' })).toContainText('Alpha malware')
})

test('Invalid case numbers leave the alert open', async ({ admin }) => {
  await button(admin, 'Alpha malware').click()
  admin.once('dialog', dialog => dialog.accept('invalid'))
  await button(admin, 'Link to existing case').click()
  await expect(admin.getByText(/Enter a case number/)).toBeVisible()
  await expect(button(admin, 'Promote to case')).toBeEnabled()
})

test('False positives leave the open queue', async ({ admin }) => {
  await button(admin, 'Alpha malware').click()
  admin.once('dialog', dialog => dialog.accept())
  await button(admin, 'Close as false positive').click()
  await expect(admin.getByRole('definition').filter({ hasText: 'False positive' })).toBeVisible()
  await admin.goto('/alert-queue')
  await expect(row(admin, 'Beta intrusion')).toBeVisible()
  await expect(row(admin, 'Alpha malware')).toHaveCount(0)
})

test('Combined filters without matches show an empty queue', async ({ admin }) => {
  await field(admin, 'Customer').selectOption({ label: 'Test Bank Alpha' })
  await field(admin, 'Severity').selectOption({ label: 'Low' })
  await expect(admin.getByText('No alerts match these filters.')).toBeVisible()
  await field(admin, 'Severity').selectOption({ label: 'High' })
  await expect(row(admin, 'Alpha malware')).toBeVisible()
  await expect(row(admin, 'Beta intrusion')).toHaveCount(0)
})

test('A promoted alert leaves the open queue and stays findable by status', async ({ admin }) => {
  await button(admin, 'Alpha malware').click()
  await button(admin, 'Promote to case').click()
  await expect(admin).toHaveURL(/\/cases\/\d+$/)
  await admin.goto('/alert-queue')
  await expect(row(admin, 'Beta intrusion')).toBeVisible()
  await expect(row(admin, 'Alpha malware')).toHaveCount(0)
  await field(admin, 'Status').selectOption({ label: 'Promoted to case' })
  await expect(row(admin, 'Alpha malware')).toContainText('Promoted to case')
  await expect(row(admin, 'Beta intrusion')).toHaveCount(0)
})

test('An alert promoted in another window cannot be promoted twice', async ({ admin }) => {
  await button(admin, 'Alpha malware').click()
  await expect(button(admin, 'Promote to case')).toBeEnabled()
  const other = await admin.context().newPage()
  await other.goto('/alert-queue')
  await button(other, 'Alpha malware').click()
  await button(other, 'Promote to case').click()
  await expect(other).toHaveURL(/\/cases\/\d+$/)
  await button(admin, 'Promote to case').click()
  await expect(admin.getByText('Alert is already linked to a case.')).toBeVisible()
  await expect(admin).toHaveURL('/alert-queue')
})

test('Source and sort order change the alert list', async ({ admin }) => {
  const first = admin.getByRole('row').nth(1)
  await expect(first).toContainText('Alpha malware')
  await field(admin, 'Sort').selectOption({ label: 'Newest first' })
  await expect(first).toContainText('Beta intrusion')
  await expect(field(admin, 'Source').getByRole('option')).toHaveText(['All', 'EDR'])
  await field(admin, 'Source').selectOption('EDR')
  await expect(row(admin, 'Alpha malware')).toBeVisible()
  await expect(row(admin, 'Beta intrusion')).toBeVisible()
})

test('Alerts can be filtered by the day they were received', async ({ admin }) => {
  await field(admin, 'Received from').fill(day(1))
  await expect(admin.getByText('No alerts match these filters.')).toBeVisible()
  await field(admin, 'Received from').fill(day(-1))
  await field(admin, 'Received until').fill(day(0))
  await expect(row(admin, 'Alpha malware')).toBeVisible()
  await field(admin, 'Severity').selectOption({ label: 'Low' })
  await expect(row(admin, 'Alpha malware')).toHaveCount(0)
  await expect(row(admin, 'Beta intrusion')).toBeVisible()
  await field(admin, 'Received from').fill('')
  await field(admin, 'Received until').fill(day(-2))
  await expect(admin.getByText('No alerts match these filters.')).toBeVisible()
})

test.describe('Bulk actions', () => {
  test.beforeEach(async ({ admin }) => {
    await admin.getByRole('checkbox', { name: 'Select Alpha malware' }).check()
    await admin.getByRole('checkbox', { name: 'Select Beta intrusion' }).check()
    await expect(admin.getByRole('region', { name: 'Bulk actions' })).toContainText('2 selected')
  })

  for (const [action, status] of [['Promote to case', 'Promoted to case'], ['Close as false positive', 'False positive']]) {
    test(action + ' handles every selected alert', async ({ admin }) => {
      admin.once('dialog', dialog => dialog.accept())
      await button(admin, action).click()
      await expect(admin.getByText('No alerts match these filters.')).toBeVisible()
      await field(admin, 'Status').selectOption({ label: status })
      await expect(row(admin, 'Alpha malware')).toContainText(status)
      await expect(row(admin, 'Beta intrusion')).toContainText(status)
    })
  }

  test('Assign to me makes the user owner of every selected alert', async ({ admin, data }) => {
    await button(admin, 'Assign to me').click()
    await expect(row(admin, 'Alpha malware')).toContainText(data.accounts.Erim.name)
    await expect(row(admin, 'Beta intrusion')).toContainText(data.accounts.Erim.name)
  })

  test('An alert handled in another window is reported as failed', async ({ admin }) => {
    const other = await admin.context().newPage()
    await other.goto('/alert-queue')
    await button(other, 'Alpha malware').click()
    await button(other, 'Promote to case').click()
    await expect(other).toHaveURL(/\/cases\/\d+$/)
    admin.once('dialog', dialog => dialog.accept())
    await button(admin, 'Close as false positive').click()
    await expect(admin.getByText('1 of 2 alerts could not be changed.')).toBeVisible()
    await field(admin, 'Status').selectOption({ label: 'Promoted to case' })
    await expect(row(admin, 'Alpha malware')).toBeVisible()
  })
})
