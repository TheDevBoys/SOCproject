import { test, expect, button, createCase, field } from './fixtures'

const pages = [
  ['/dashboard', 'Dashboard'],
  ['/alert-queue', 'Alert queue'],
  ['/cases', 'Cases'],
  ['CASE', 'Case details'],
  ['/customers', 'Customers'],
  ['/users-roles', 'Users & roles'],
  ['/customer-access', 'Customer access'],
  ['/retention-policy', 'Retention policy'],
  ['/audit-log', 'Audit log'],
  ['/reports', 'SOC reports'],
  ['/account', 'My account'],
  ['/account/security', 'Security'],
]

for (const [path, title] of pages) {
  test(title + ' has a page title and fits on phone and tablet', async ({ admin, data }) => {
    for (const width of [320, 375, 768]) {
      await admin.setViewportSize({ width, height: 900 })
      await admin.goto(path === 'CASE' ? '/cases/' + data.active : path)
      await expect(admin.getByRole('heading', { level: 1 })).toBeVisible()
      await admin.waitForLoadState('networkidle')
      await expect(admin).toHaveTitle(title + ' | DevBoys')
      expect(await admin.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(0)
    }
  })
}

test('The phone menu starts closed, opens over the page and closes after navigation', async ({ admin }) => {
  await admin.setViewportSize({ width: 375, height: 812 })
  await admin.goto('/dashboard')
  const main = admin.getByRole('main')
  await expect(button(admin, 'Expand menu')).toBeVisible()
  const before = await main.boundingBox()

  await button(admin, 'Expand menu').click()
  await expect(admin.getByRole('navigation').getByText('Customers', { exact: true })).toBeVisible()
  expect((await main.boundingBox())?.width).toBe(before?.width)
  await admin.mouse.click(350, 400)
  await expect(button(admin, 'Expand menu')).toBeVisible()

  await button(admin, 'Expand menu').click()
  await admin.getByRole('navigation').getByRole('link', { name: 'Customers', exact: true }).click()
  await expect(admin).toHaveURL(/\/customers$/)
  await expect(button(admin, 'Expand menu')).toBeVisible()
})

for (const [path, label] of [
  ['/alert-queue', 'Severity'],
  ['/cases', 'Severity'],
  ['/audit-log', 'Actor'],
  ['/users-roles', 'Email'],
  ['/reports', 'Compliance'],
  ['/reports', 'Alerts received'],
  ['/customers', 'Status'],
  ['/customers', 'Response time (min)'],
  ['/users-roles', 'Permissions'],
  ['CASE', 'Verdict'],
  ['/dashboard', 'Remaining'],
  ['/customer-access', 'Granted by'],
  ['/retention-policy', 'Counted from'],
  ['/retention-policy', 'Unknown date'],
  ['/retention-policy', 'Evidence (default label)'],
]) {
  test('The table with ' + label + ' on ' + path + ' shows cards on a phone and a table on a desktop', async ({ admin, data }) => {
    if (path === '/reports') await createCase(admin, 'Test Bank Alpha', 'Case with SLA', 'High')
    await admin.goto(path === 'CASE' ? '/cases/' + data.active : path)
    if (label === 'Unknown date') await button(admin, 'Run dry run').click()
    if (label === 'Verdict') {
      await field(admin, 'Observable value').fill('sensor-with-a-long-name.subdomain.example.test')
      await button(admin, 'Add').click()
    }
    const table = admin.getByRole('table').filter({ has: admin.locator('td[data-label="' + label + '"]') })
    const cell = table.locator('td[data-label="' + label + '"]').first()
    const layout = () => cell.evaluate(element => ({
      display: getComputedStyle(element).display,
      label: getComputedStyle(element, '::before').content,
    }))
    await expect(cell).toBeVisible()
    expect(await layout()).toEqual({ display: 'table-cell', label: 'none' })
    await expect(table.getByRole('columnheader').first()).toBeVisible()

    for (const width of [320, 375]) {
      await admin.setViewportSize({ width, height: 900 })
      expect(await layout()).toEqual({ display: 'grid', label: '"' + label + '"' })
      await expect(table.getByRole('row').first()).toBeVisible()
      await expect(table.getByRole('cell').first()).toBeVisible()
      expect(await table.evaluate(element => element.parentElement!.scrollWidth - element.parentElement!.clientWidth)).toBeLessThanOrEqual(0)
    }

    await admin.emulateMedia({ media: 'print' })
    expect(await layout()).toEqual({ display: 'table-cell', label: 'none' })
  })
}

test.describe('Phone controls', () => {
  test.use({ scenario: 'pending' })

  for (const [path, title] of pages) {
    test(title + ' keeps content visible and form text readable on a phone', async ({ admin, data }) => {
      for (const width of [320, 375]) {
        await admin.setViewportSize({ width, height: 900 })
        await admin.goto(path === 'CASE' ? '/cases/' + data.active : path)
        await expect(admin.getByRole('heading', { level: 1 })).toBeVisible()
        await admin.waitForLoadState('networkidle')
        const problems = await admin.getByRole('main').evaluate(main => {
          const fields = [...main.querySelectorAll('input:not([type=checkbox], [type=radio], [type=file]), select, textarea')]
          const boxes = [...main.querySelectorAll('input, select, textarea, button')].map(element => element.getBoundingClientRect())
          return {
            tabsOutside: [...main.querySelectorAll('nav')].filter(element => element.scrollWidth > element.clientWidth + 1).length,
            lowTargets: [...main.querySelectorAll('a, input:is([type=checkbox], [type=radio]), input[type=file]')]
              .map(element => element.matches('input') ? element.closest('label') ?? element : element)
              .filter(element => element.checkVisibility() && !(element.matches('a') && element.closest('p')))
              .filter(element => element.getBoundingClientRect().height < (element.matches('input[type=checkbox]') ? 24 : 44))
              .map(element => element.textContent),
            small: fields.filter(element => parseFloat(getComputedStyle(element).fontSize) < 16).length,
            clipped: [...main.querySelectorAll('section')].filter(element => element.scrollWidth > element.clientWidth + 1).length,
            overlapping: boxes.filter((a, index) => boxes.slice(index + 1).some(b =>
              Math.min(a.right, b.right) - Math.max(a.left, b.left) > 2 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 2)).length,
          }
        })
        expect(problems).toEqual({ tabsOutside: 0, lowTargets: [], small: 0, clipped: 0, overlapping: 0 })
      }
    })
  }
})

for (const [path, label, value] of [['/alert-queue', 'Severity', 'High'], ['/audit-log', 'Result', 'Success']]) {
  test('The filters on ' + path + ' collapse on a phone and stay visible on a desktop', async ({ admin }) => {
    await admin.goto(path)
    const toggle = admin.getByRole('button', { name: /^Filters/ })
    const filter = admin.getByRole('main').getByRole('combobox', { name: label, exact: true })
    await expect(filter).toBeVisible()
    await expect(toggle).toBeHidden()

    await admin.setViewportSize({ width: 375, height: 812 })
    await expect(admin.getByRole('main').getByRole('searchbox')).toBeVisible()
    await expect(filter).toBeHidden()
    await expect(toggle).toHaveText('Filters')
    await expect(toggle).toHaveAttribute('aria-expanded', 'false')
    await toggle.focus()
    await admin.keyboard.press('Enter')
    await expect(toggle).toHaveAttribute('aria-expanded', 'true')
    await filter.selectOption({ label: value })
    await expect(toggle).toHaveText('Filters (1 active)')
    await toggle.click()
    await expect(filter).toBeHidden()
    await expect(toggle).toHaveText('Filters (1 active)')
  })
}

test('The alert filters open on a phone when their options cannot be loaded', async ({ admin }) => {
  await admin.setViewportSize({ width: 375, height: 812 })
  await admin.route('**/api/customers', route => route.fulfill({ status: 500, json: {} }))
  await admin.goto('/alert-queue')
  await expect(admin.getByRole('button', { name: /^Filters/ })).toHaveAttribute('aria-expanded', 'true')
  await expect(admin.getByRole('main').getByRole('alert').first()).toBeVisible()
})

test.describe('Small desktop and tablet', () => {
  test.use({ scenario: 'pending' })

  for (const [path, title] of pages) {
    test(title + ' has no overlapping or clipped content between 701 and 1440 pixels', async ({ admin, data }) => {
      for (const width of [701, 768, 1024, 1280, 1440]) {
        await admin.setViewportSize({ width, height: 900 })
        await admin.goto(path === 'CASE' ? '/cases/' + data.active : path)
        await expect(admin.getByRole('heading', { level: 1 })).toBeVisible()
        await admin.waitForLoadState('networkidle')
        expect((await field(admin, 'Search alerts, cases and observables').boundingBox())!.width).toBeGreaterThan(230)
        const problems = await admin.getByRole('main').evaluate(main => {
          const seen = [...main.querySelectorAll('*')].filter(element => element.checkVisibility() && element.getBoundingClientRect().width > 1)
          const texts = seen.filter(element => element.matches('input, select, textarea, button') ||
            (element.closest('table') && [...element.childNodes].some(node => node.nodeType === 3 && node.textContent!.trim())))
          const boxes = texts.filter(element => !texts.some(other => other !== element && other.contains(element))).map(element => {
            if (element.matches('input, select, textarea, button')) return element.getBoundingClientRect()
            const range = document.createRange()
            range.selectNodeContents(element)
            return range.getBoundingClientRect()
          })
          return {
            overlapping: boxes.filter((a, index) => boxes.slice(index + 1).some(b =>
              Math.min(a.right, b.right) - Math.max(a.left, b.left) > 2 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 2)).length,
            clipped: seen.filter(element => element.matches('section') && element.scrollWidth > element.clientWidth + 1).length,
            smallText: seen.filter(element => element.textContent && parseFloat(getComputedStyle(element).fontSize) < 12).length,
            lowTargets: seen.filter(element => element.matches('a, button, input, select, summary') && !element.closest('p'))
              .map(element => element.closest('label') ?? element)
              .filter(element => element.getBoundingClientRect().height < 24).map(element => element.textContent),
          }
        })
        expect(problems, width + ' pixels').toEqual({ overlapping: 0, clipped: 0, smallText: 0, lowTargets: [] })
      }
    })
  }
})
