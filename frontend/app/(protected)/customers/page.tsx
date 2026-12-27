'use client'

import { useCallback, useEffect, useState, type FormEvent } from 'react'
import Button from '../../../src/components/ui/Button'
import Card from '../../../src/components/ui/Card'
import DropDown from '../../../src/components/ui/DropDown'
import TextField from '../../../src/components/ui/TextField'
import SelectField from '../../../src/components/ui/SelectField'
import CustomerSlaSettings from '../../../src/components/customers/CustomerSlaSettings'
import { usePermission } from '../../../src/hooks/usePermission'
import { createCustomer, getCustomers, updateCustomer } from '../../../src/services/customers'
import styles from './page.module.css'
import type { Customer, CustomerInput, CustomerStatus, DataIsolation } from '../../../src/types/customer'

const emptyCustomer: Customer = {
  id: 0,
  name: '',
  sector: 'Bank',
  dataIsolation: 'SharedRowLevelSecurity',
  retentionDays: 90,
  dataResidency: 'Netherlands',
  contactName: '',
  contactEmail: '',
  status: 'Onboarding',
  canModify: false,
}

const sectors = ['Bank', 'Healthcare', 'Government', 'Logistics', 'Retail', 'Energy', 'Education', 'Insurance']

const dataIsolationLabels: Record<DataIsolation, string> = {
  SharedRowLevelSecurity: 'Shared, row-level security',
  OwnSchema: 'Own schema',
  OwnDatabase: 'Own database',
}

const statusBadges: Record<CustomerStatus, string> = {
  Active: styles.activeBadge,
  Onboarding: styles.warningBadge,
  Inactive: styles.inactiveBadge,
}

type FormErrors = {
  name?: string
  dataResidency?: string
  contactName?: string
  contactEmail?: string
}

// The fields the backend accepts: everything except id, status and canModify.
function toInput(customer: Customer): CustomerInput {
  return {
    name: customer.name.trim(),
    sector: customer.sector,
    dataIsolation: customer.dataIsolation,
    retentionDays: customer.retentionDays,
    dataResidency: customer.dataResidency.trim(),
    contactName: customer.contactName.trim(),
    contactEmail: customer.contactEmail.trim(),
  }
}

export default function CustomersPage() {
  const canCreate = usePermission('customer.create')
  const hasUpdatePermission = usePermission('customer.update')

  const [customers, setCustomers] = useState<Customer[]>([])
  const [form, setForm] = useState<Customer>(emptyCustomer)
  const [errors, setErrors] = useState<FormErrors>({})
  const [search, setSearch] = useState('')
  const [sector, setSector] = useState('all')
  const [status, setStatus] = useState('all')
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [listError, setListError] = useState<string | null>(null)
  const [formError, setFormError] = useState<string | null>(null)
  const [saved, setSaved] = useState<string | null>(null)

  const isNew = form.id === 0
  const canUpdate = hasUpdatePermission && form.canModify
  // A new customer needs customer.create, an existing one customer.update.
  const canSave = isNew ? canCreate : canUpdate
  const showForm = !isNew || canCreate
  const fieldsDisabled = !canSave || saving
  const cardTitle = isNew && canCreate ? 'New customer' : !isNew && canUpdate ? 'Edit customer' : 'Customer details'

  const visibleCustomers = customers.filter(customer =>
    customer.name.toLowerCase().includes(search.toLowerCase()) &&
    (sector === 'all' || customer.sector === sector) &&
    (status === 'all' || customer.status === status)
  )

  // Loads the list. selectId keeps (or picks) the customer in the form after saving.
  const load = useCallback(async (selectId?: number) => {
    try {
      const data = [...(await getCustomers())].sort((a, b) => a.name.localeCompare(b.name))
      setCustomers(data)
      setListError(null)
      const selected = data.find(customer => customer.id === selectId) ?? data[0]
      setForm(selected ?? emptyCustomer)
    } catch (err) {
      setListError(err instanceof Error ? err.message : 'Could not load customers.')
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    void load()
  }, [load])

  function selectCustomer(customer: Customer) {
    setForm(customer)
    setErrors({})
    setFormError(null)
    setSaved(null)
  }

  function addCustomer() {
    if (!canCreate || saving) return
    setForm(emptyCustomer)
    setErrors({})
    setFormError(null)
    setSaved(null)
  }

  function updateField(field: keyof Customer, value: string | number) {
    if (!canSave || saving) return
    setForm({ ...form, [field]: value })
  }

  async function saveCustomer(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!canSave || saving) return

    const input = toInput(form)
    const newErrors: FormErrors = {}

    if (input.name === '') {
      newErrors.name = 'Name is required.'
    } else if (input.name.length > 100) {
      newErrors.name = 'Use no more than 100 characters.'
    }

    if (input.dataResidency.length > 50) {
      newErrors.dataResidency = 'Use no more than 50 characters.'
    }

    if (input.contactName.length > 100) {
      newErrors.contactName = 'Use no more than 100 characters.'
    }

    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(input.contactEmail)) {
      newErrors.contactEmail = 'Enter a valid email address.'
    } else if (input.contactEmail.length > 254) {
      newErrors.contactEmail = 'Use no more than 254 characters.'
    }

    setErrors(newErrors)

    if (Object.keys(newErrors).length > 0) {
      return
    }

    setSaving(true)
    setFormError(null)
    setSaved(null)
    try {
      const result = isNew
        ? await createCustomer(input)
        : await updateCustomer(form.id, { ...input, status: form.status })
      await load(result.id)
      setSaved(isNew ? `${result.name} was added.` : `${result.name} was saved.`)
    } catch (err) {
      setFormError(err instanceof Error ? err.message : 'Could not save the customer.')
    } finally {
      setSaving(false)
    }
  }

  function cancelEdit() {
    if (saving) return
    setForm(customers.find(customer => customer.id === form.id) || customers[0] || emptyCustomer)
    setErrors({})
    setFormError(null)
    setSaved(null)
  }

  async function deactivateCustomer() {
    if (!canUpdate || isNew || saving) return
    if (!window.confirm(`Deactivate ${form.name}? The customer stays in the list as Inactive.`)) {
      return
    }

    const savedCustomer = customers.find(customer => customer.id === form.id)
    if (!savedCustomer) return

    setSaving(true)
    setFormError(null)
    setSaved(null)
    try {
      // Only the status changes; unsaved edits in the form are not sent along.
      const result = await updateCustomer(savedCustomer.id, { ...toInput(savedCustomer), status: 'Inactive' })
      await load(result.id)
      setSaved(`${result.name} was deactivated.`)
    } catch (err) {
      setFormError(err instanceof Error ? err.message : 'Could not deactivate the customer.')
    } finally {
      setSaving(false)
    }
  }

  return (
    <main className={styles.main}>
      <div className={styles.pageHeader}>
        <div>
          <h1>Customers</h1>
          <p>A customer is the boundary for data, permissions and SLA. {customers.length} customers; the list shows {visibleCustomers.length}.</p>
        </div>
        {canCreate && <Button type="button" onClick={addCustomer} disabled={saving}>Add customer</Button>}
      </div>

      <div className={styles.layout}>
        <section className={styles.card} aria-label="Customer list">
          <div className={styles.filters}>
            <input
              type="search"
              className={styles.search}
              placeholder="Search customers"
              aria-label="Search customers"
              value={search}
              onChange={event => setSearch(event.target.value)}
            />
            <DropDown aria-label="Sector filter" value={sector} onChange={event => setSector(event.target.value)}>
              <option value="all">All sectors</option>
              {sectors.map(item => (
                <option key={item} value={item}>{item}</option>
              ))}
            </DropDown>
            <DropDown aria-label="Status filter" value={status} onChange={event => setStatus(event.target.value)}>
              <option value="all">All statuses</option>
              <option value="Active">Active</option>
              <option value="Onboarding">Onboarding</option>
              <option value="Inactive">Inactive</option>
            </DropDown>
          </div>
          <div className={styles.tableWrapper}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th>Customer</th>
                  <th>Sector</th>
                  <th>Data isolation</th>
                  <th>Status</th>
                </tr>
              </thead>
              <tbody>
                {visibleCustomers.map(customer => (
                  <tr
                    key={customer.id}
                    className={[customer.id === form.id && styles.selectedRow, customer.status === 'Inactive' && styles.inactiveRow].filter(Boolean).join(' ')}
                  >
                    <td>
                      <button type="button" className={styles.customerName} onClick={() => selectCustomer(customer)}>
                        {customer.name}
                      </button>
                    </td>
                    <td>{customer.sector}</td>
                    <td>{dataIsolationLabels[customer.dataIsolation]}</td>
                    <td><span className={statusBadges[customer.status]}>{customer.status}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {listError && <p role="alert" className={styles.formError}>{listError}</p>}
          {visibleCustomers.length === 0 && (loading || !listError) && (
            <p className={styles.empty}>{loading ? 'Loading customers…' : 'No customers found.'}</p>
          )}
        </section>

        <Card title={cardTitle} titleId="customer-form-title" subtitle={isNew ? undefined : form.name}>
          {showForm ? (
            <form className={styles.form} onSubmit={saveCustomer} noValidate>
              <TextField id="customer-name" label="Name" maxLength={100} value={form.name} onChange={event => updateField('name', event.target.value)} error={errors.name} disabled={fieldsDisabled} />
              <SelectField id="customer-sector" label="Sector" value={form.sector} onChange={event => updateField('sector', event.target.value)} disabled={fieldsDisabled}>
                {sectors.map(item => (
                  <option key={item} value={item}>{item}</option>
                ))}
              </SelectField>
              <fieldset className={styles.isolation} disabled={fieldsDisabled}>
                <legend>Data isolation</legend>
                {Object.entries(dataIsolationLabels).map(([value, label]) => (
                  <label key={value}>
                    <input
                      type="radio"
                      name="dataIsolation"
                      value={value}
                      checked={form.dataIsolation === value}
                      onChange={() => updateField('dataIsolation', value)}
                    />
                    {label}
                  </label>
                ))}
                <p>Banks and healthcare providers often have stricter data separation rules. Changing this requires a migration.</p>
              </fieldset>
              <SelectField id="customer-retention" label="Default retention period" value={form.retentionDays} onChange={event => updateField('retentionDays', Number(event.target.value))} disabled={fieldsDisabled}>
                <option value={30}>30 days</option>
                <option value={90}>90 days</option>
              </SelectField>
              <TextField id="customer-residency" label="Data residency" maxLength={50} value={form.dataResidency} onChange={event => updateField('dataResidency', event.target.value)} error={errors.dataResidency} disabled={fieldsDisabled} />
              <TextField id="customer-contact-name" label="Contact name" maxLength={100} value={form.contactName} onChange={event => updateField('contactName', event.target.value)} error={errors.contactName} disabled={fieldsDisabled} />
              <TextField id="customer-contact-email" label="Contact email" type="email" maxLength={254} value={form.contactEmail} onChange={event => updateField('contactEmail', event.target.value)} error={errors.contactEmail} disabled={fieldsDisabled} />
              {/* A new customer always starts as Onboarding; an existing one can change status here. */}
              {!isNew && (
                <SelectField id="customer-status" label="Status" value={form.status} onChange={event => updateField('status', event.target.value)} disabled={fieldsDisabled}>
                  <option value="Onboarding">Onboarding</option>
                  <option value="Active">Active</option>
                  <option value="Inactive">Inactive</option>
                </SelectField>
              )}
              {formError && <p role="alert" className={styles.formError}>{formError}</p>}
              {saved && <p role="status" className={styles.formSaved}>{saved}</p>}
              {canSave ? (
                <>
                  <div className={styles.actions}>
                    <Button type="submit" loading={saving}>Save</Button>
                    <Button type="button" variant="secondary" onClick={cancelEdit} disabled={saving}>Cancel</Button>
                    {!isNew && form.status !== 'Inactive' && (
                      <Button type="button" variant="secondary" loading={saving} disabled={saving} onClick={deactivateCustomer}>Deactivate customer</Button>
                    )}
                  </div>
                  <p className={styles.note}>Changes are recorded in the audit log with name and time.</p>
                </>
              ) : !form.canModify && (
                <p className={styles.note}>You have read-only access to this customer.</p>
              )}
            </form>
          ) : (
            <p className={styles.note}>
              {loading ? 'Loading customers…' : listError ? 'No customer selected.' : customers.length === 0 ? 'No customers available.' : 'Select a customer to view details.'}
            </p>
          )}
        </Card>
      </div>

      {/* SLA settings of a customer, also from the backend. */}
      <CustomerSlaSettings customers={customers} customersLoading={loading} customersError={listError} />
    </main>
  )
}
