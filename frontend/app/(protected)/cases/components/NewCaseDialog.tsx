'use client'

import { useEffect, useState, type FormEvent } from 'react'
import Button from '../../../../src/components/ui/Button'
import DropDown from '../../../../src/components/ui/DropDown'
import TextField from '../../../../src/components/ui/TextField'
import { createTicket, getCustomersForNewTicket } from '../../../../src/services/tickets'
import type { CustomerSummary } from '../../../../src/types/customer'
import type { NewTicket, Severity, Ticket } from '../../../../src/types/ticket'
import UserDialog from '../../users-roles/components/UserDialog'
import styles from '../page.module.css'

const levels: Severity[] = ['Critical', 'High', 'Medium', 'Low']

type NewCaseDialogProps = {
  onClose: () => void
  onCreated: (ticket: Ticket) => void
}

// Registers a case that did not come in as an alert, for example a report by phone.
export default function NewCaseDialog({ onClose, onCreated }: NewCaseDialogProps) {
  const [customers, setCustomers] = useState<CustomerSummary[] | null>(null)
  const [customerId, setCustomerId] = useState('')
  const [title, setTitle] = useState('')
  const [description, setDescription] = useState('')
  const [severity, setSeverity] = useState<Severity>('Medium')
  const [priority, setPriority] = useState<NewTicket['priority']>('')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let cancelled = false

    getCustomersForNewTicket()
      .then(data => {
        if (cancelled) return
        setCustomers(data)
        // Only one customer: nothing to choose.
        if (data.length === 1) setCustomerId(String(data[0].id))
      })
      .catch(err => {
        if (!cancelled) setError(err instanceof Error ? err.message : 'Could not load the customers.')
      })

    return () => {
      cancelled = true
    }
  }, [])

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving) return

    if (title.trim() === '') {
      setError('Enter a title.')
      return
    }

    setError(null)
    setSaving(true)
    try {
      onCreated(await createTicket({
        title: title.trim(),
        description: description.trim(),
        severity,
        priority,
        customerId: Number(customerId),
      }))
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not create the case.')
      setSaving(false)
    }
  }

  return (
    <UserDialog
      title="New case"
      description="Register a report that did not come in as an alert. Both SLA timers start when you create the case."
      busy={saving}
      onClose={onClose}
    >
      <form className={styles.form} onSubmit={save}>
        <DropDown
          id="new-case-customer"
          label="Customer"
          value={customerId}
          onChange={event => setCustomerId(event.target.value)}
          error={customers?.length === 0 ? 'You do not have full access to any customer.' : undefined}
          loading={customers === null}
          disabled={saving}
          required
        >
          <option value="" disabled>Select a customer</option>
          {customers?.map(customer => <option key={customer.id} value={customer.id}>{customer.name}</option>)}
        </DropDown>
        <TextField id="new-case-title" label="Title" value={title} onChange={event => setTitle(event.target.value)} maxLength={200} disabled={saving} required />
        <label className={styles.textAreaLabel}>
          Description
          <textarea className={styles.textArea} value={description} onChange={event => setDescription(event.target.value)} maxLength={4000} disabled={saving} />
        </label>
        <div className={styles.formRow}>
          <DropDown id="new-case-severity" label="Severity" value={severity} onChange={event => setSeverity(event.target.value as Severity)} disabled={saving}>
            {levels.map(level => <option key={level} value={level}>{level}</option>)}
          </DropDown>
          <DropDown id="new-case-priority" label="Priority (sets the SLA)" value={priority} onChange={event => setPriority(event.target.value as NewTicket['priority'])} disabled={saving}>
            <option value="">Same as severity</option>
            {levels.map(level => <option key={level} value={level}>{level}</option>)}
          </DropDown>
        </div>
        {error && <p role="alert" className={styles.error}>{error}</p>}
        <div className={styles.formActions}>
          <Button variant="secondary" disabled={saving} onClick={onClose}>Cancel</Button>
          <Button type="submit" loading={saving} disabled={!customers?.length}>Create case</Button>
        </div>
      </form>
    </UserDialog>
  )
}
