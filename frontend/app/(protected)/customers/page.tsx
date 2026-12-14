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
  contactEmail?: string
}

// The fields the backend accepts: everything except id and status.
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
  const canUpdate = usePermission('customer.update')

  const [customers, setCustomers] = useState<Customer[]>([])
  const [form, setForm] = useState<Customer>(emptyCustomer)
  const [errors, setErrors] = useState<FormErrors>({})
  const [search, setSearch] = useState('')
  const [sector, setSector] = useState('all')
  const [status, setStatus] = useState('all')
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [saved, setSaved] = useState<string | null>(null)

  const isNew = form.id === 0
  // A new customer needs customer.create, an existing one customer.update.
  const canSave = isNew ? canCreate : canUpdate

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
      setError(null)
      const selected = data.find(customer => customer.id === selectId) ?? data[0]
      setForm(selected ?? emptyCustomer)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load customers.')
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
    setSaved(null)
  }

  function addCustomer() {
    setForm(emptyCustomer)
    setErrors({})
    setSaved(null)
  }

  function updateField(field: keyof Customer, value: string | number) {
    setForm({ ...form, [field]: value })
  }

  async function saveCustomer(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    const newErrors: FormErrors = {}

    if (form.name.trim() === '') {
      newErrors.name = 'Name is required.'
    }

    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(form.contactEmail.trim())) {
      newErrors.contactEmail = 'Enter a valid email address.'
    }

    setErrors(newErrors)

    if (newErrors.name || newErrors.contactEmail) {
      return
    }

    setSaving(true)
    setError(null)
    setSaved(null)
    try {
      const result = isNew
        ? await createCustomer(toInput(form))
        : await updateCustomer(form.id, { ...toInput(form), status: form.status })
      await load(result.id)
      setSaved(isNew ? `${result.name} was added.` : `${result.name} was saved.`)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save the customer.')
    } finally {
      setSaving(false)
    }
  }

  function cancelEdit() {
    setForm(customers.find(customer => customer.id === form.id) || customers[0] || emptyCustomer)
    setErrors({})
    setSaved(null)
  }

  async function deactivateCustomer() {
    if (!window.confirm(`Deactivate ${form.name}? The customer stays in the list as Inactive.`)) {
      return
    }

    const savedCustomer = customers.find(customer => customer.id === form.id)
    if (!savedCustomer) return

    setSaving(true)
    setError(null)
    setSaved(null)
    try {
      // Only the status changes; unsaved edits in the form are not sent along.
      const result = await updateCustomer(savedCustomer.id, { ...toInput(savedCustomer), status: 'Inactive' })
      await load(result.id)
      setSaved(`${result.name} was deactivated.`)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not deactivate the customer.')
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
        {canCreate && <Button type="button" onClick={addCustomer}>Add customer</Button>}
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
          {visibleCustomers.length === 0 && <p className={styles.empty}>{loading ? 'Loading customers…' : 'No customers found.'}</p>}
        </section>

        <Card title={isNew ? 'New customer' : 'Edit customer'} titleId="customer-form-title" subtitle={isNew ? undefined : form.name}>
          <form className={styles.form} onSubmit={saveCustomer} noValidate>
            <TextField id="customer-name" label="Name" value={form.name} onChange={event => updateField('name', event.target.value)} error={errors.name} />
            <SelectField id="customer-sector" label="Sector" value={form.sector} onChange={event => updateField('sector', event.target.value)}>
              {sectors.map(item => (
                <option key={item} value={item}>{item}</option>
              ))}
            </SelectField>
            <fieldset className={styles.isolation}>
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
            <SelectField id="customer-retention" label="Default retention period" value={form.retentionDays} onChange={event => updateField('retentionDays', Number(event.target.value))}>
              <option value={30}>30 days</option>
              <option value={90}>90 days</option>
            </SelectField>
            <TextField id="customer-residency" label="Data residency" value={form.dataResidency} onChange={event => updateField('dataResidency', event.target.value)} />
            <TextField id="customer-contact-name" label="Contact name" value={form.contactName} onChange={event => updateField('contactName', event.target.value)} />
            <TextField id="customer-contact-email" label="Contact email" type="email" value={form.contactEmail} onChange={event => updateField('contactEmail', event.target.value)} error={errors.contactEmail} />
            {/* A new customer always starts as Onboarding; an existing one can change status here. */}
            {!isNew && (
              <SelectField id="customer-status" label="Status" value={form.status} onChange={event => updateField('status', event.target.value)}>
                <option value="Onboarding">Onboarding</option>
                <option value="Active">Active</option>
                <option value="Inactive">Inactive</option>
              </SelectField>
            )}
            {error && <p role="alert" className={styles.formError}>{error}</p>}
            {saved && <p role="status" className={styles.formSaved}>{saved}</p>}
            <div className={styles.actions}>
              <Button type="submit" loading={saving} disabled={!canSave}>Save</Button>
              <Button type="button" variant="secondary" onClick={cancelEdit} disabled={saving}>Cancel</Button>
              {!isNew && form.status !== 'Inactive' && (
                <Button type="button" variant="secondary" loading={saving} disabled={!canUpdate} onClick={deactivateCustomer}>Deactivate customer</Button>
              )}
            </div>
            <p className={styles.note}>Changes are recorded in the audit log with name and time.</p>
          </form>
        </Card>
      </div>

      {/* SLA settings of a customer, also from the backend. */}
      <CustomerSlaSettings />
    </main>
  )
}
