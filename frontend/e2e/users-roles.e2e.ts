import { test, expect, button, field, row } from './fixtures'
import type { Page } from '@playwright/test'

async function actions(page: Page, name: string) {
  await page.goto('/users-roles')
  await button(page, 'Actions for ' + name).click()
  return page.getByRole('dialog')
}

test('Superuser can update their own name', async ({ admin, data }) => {
  await actions(admin, data.accounts.Erim.name)
  await button(admin, 'Edit details').click()
  await field(admin, 'Name').fill('Updated Operator')
  await button(admin, 'Save changes').click()
  await expect(row(admin, 'Updated Operator')).toBeVisible()
  await admin.reload()
  await expect(row(admin, 'Updated Operator')).toContainText(data.accounts.Erim.email)
})

test('Another Superuser cannot edit a protected account', async ({ admin, data }) => {
  const menu = await actions(admin, data.accounts.Nazih.name)
  await expect(menu).toBeVisible()
  await expect(menu.getByRole('button', { name: /Edit|Deactivate|Delete|Reactivate/i })).toHaveCount(0)
})

test('Account manager cannot modify a Superuser or manage roles', async ({ page, login, data }) => {
  await login('Stijn')
  await page.goto('/users-roles')
  const target = row(page, data.accounts.Nazih.email)
  await expect(target).toBeVisible()
  await expect(target.getByRole('button')).toHaveCount(0)
  await expect(button(page, 'New role')).toHaveCount(0)
  await expect(button(page, 'Actions for ' + data.accounts.Boran.name)).toBeVisible()
})

test('A duplicate email leaves the editor open', async ({ admin, data }) => {
  const dialog = await actions(admin, data.accounts.Boran.name)
  await button(admin, 'Edit details').click()
  await field(admin, 'Email').fill(data.accounts.Erim.email)
  await button(admin, 'Save changes').click()
  await expect(dialog.getByRole('alert')).toContainText(/already|in use/i)
})

test('Cancel discards edits', async ({ admin, data }) => {
  await actions(admin, data.accounts.Boran.name)
  await button(admin, 'Edit details').click()
  await field(admin, 'Name').fill('Discard changes')
  await button(admin, 'Cancel').click()
  await expect(row(admin, data.accounts.Boran.email)).toContainText(data.accounts.Boran.name)
})

test('Deactivation persists after reload', async ({ admin, data }) => {
  await actions(admin, data.accounts.Yannick.name)
  await button(admin, 'Deactivate or delete').click()
  await button(admin, 'Deactivate user').click()
  await button(admin, 'Deactivate user').click()
  await expect(row(admin, data.accounts.Yannick.email)).toContainText('Inactive')
  await admin.reload()
  await expect(row(admin, data.accounts.Yannick.email)).toContainText('Inactive')
})

test('A new invitation appears as invited', async ({ admin }) => {
  await admin.goto('/users-roles')
  await button(admin, 'Invite user').click()
  await admin.getByPlaceholder('Enter full name').fill('Test Invite')
  await admin.getByPlaceholder('name@company.com').fill('invite@example.test')
  await button(admin, 'Send invitation').click()
  await expect(row(admin, 'invite@example.test')).toContainText('Invited')
})

test('A custom role can be created and removed', async ({ admin }) => {
  await admin.goto('/users-roles')
  await button(admin, 'New role').click()
  await field(admin, 'Role name').fill('Observer')
  await button(admin, 'Save changes').click()
  await button(admin, 'Actions for Observer').click()
  await button(admin, 'Delete role').click()
  await button(admin, 'Delete role').click()
  await expect(admin.getByRole('dialog')).toHaveCount(0)
  await admin.reload()
  await expect(button(admin, 'New role')).toBeEnabled()
  await expect(row(admin, 'Observer')).toHaveCount(0)
})

test('Roles assigned to users cannot be deleted', async ({ admin }) => {
  await actions(admin, 'Tier 2 analyst')
  await expect(button(admin, 'Delete role')).toBeDisabled()
})

test('The user role editor excludes Superuser', async ({ admin, data }) => {
  await actions(admin, data.accounts.Boran.name)
  await button(admin, 'Edit role and permissions').click()
  const roles = admin.getByRole('dialog').getByRole('combobox', { name: 'Role' })
  await expect(roles).toHaveValue('Tier2')
  await expect(roles.getByRole('option', { name: 'Superuser' })).toHaveCount(0)
})

test('Role changes are visible after reopening the users list', async ({ admin, data }) => {
  await actions(admin, data.accounts.Yannick.name)
  await button(admin, 'Edit role and permissions').click()
  await admin.getByRole('dialog').getByRole('combobox', { name: 'Role' }).selectOption('Tier2')
  await button(admin, 'Save changes').click()
  await expect(row(admin, data.accounts.Yannick.email)).toContainText('Tier 2 analyst')
  await admin.reload()
  await expect(row(admin, data.accounts.Yannick.email)).toContainText('Tier 2 analyst')
})
