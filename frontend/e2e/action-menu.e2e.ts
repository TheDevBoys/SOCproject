import { test, expect, button, openMenu } from './fixtures'

test.beforeEach(async ({ login, page, data }) => {
  await login('Boran')
  await page.goto('/cases/' + data.active)
})

test('The case menu holds the less used actions', async ({ page }) => {
  await expect(button(page, /^Escalate to Tier/)).toBeVisible()
  await expect(button(page, 'Hand over')).toHaveCount(0)
  await openMenu(page)
  for (const name of ['Hand over', 'Unassign', 'Close case']) await expect(button(page, name)).toBeVisible()
  await expect(page.getByRole('link', { name: 'Export (PDF)' })).toBeVisible()
})

test('The case menu works with the keyboard', async ({ page }) => {
  const trigger = button(page, /^More actions/)
  await trigger.focus()
  await page.keyboard.press('Enter')
  await expect(trigger).toHaveAttribute('aria-expanded', 'true')
  await page.keyboard.press('Tab')
  await expect(button(page, 'Hand over')).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(button(page, 'Hand over')).toHaveCount(0)
  await expect(trigger).toBeFocused()
})

test('The case menu closes after a click outside or a choice', async ({ page }) => {
  await openMenu(page)
  await page.getByRole('heading', { name: 'Alpha phishing' }).click()
  await expect(button(page, 'Hand over')).toHaveCount(0)
  await openMenu(page)
  await button(page, 'Hand over').click()
  await expect(page.getByRole('dialog')).toBeVisible()
  await expect(button(page, 'Close case')).toHaveCount(0)
})

for (const width of [320, 1280]) {
  test('The open case menu stays on screen at ' + width + ' px', async ({ page }) => {
    await page.setViewportSize({ width, height: 700 })
    await openMenu(page)
    const menu = page.getByRole('group', { name: /^More actions/ })
    for (let scroll = 0; scroll < 2; scroll++) {
      await expect(menu).toBeInViewport({ ratio: 1 })
      await page.mouse.wheel(0, 60)
    }
  })
}
