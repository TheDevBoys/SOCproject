'use client'

import { useState, type SubmitEvent } from 'react'
import Button from '../../../../../src/components/ui/Button'
import Card from '../../../../../src/components/ui/Card'
import DropDown from '../../../../../src/components/ui/DropDown'
import Message from '../../../../../src/components/ui/Message'
import textStyles from '../../../../../src/components/ui/Text.module.css'
import TextField from '../../../../../src/components/ui/TextField'
import { createAccessRequest } from '../../../../../src/services/accessRequests'
import type { CustomerSummary } from '../../../../../src/types/customer'
import { durationOptions } from '../../../../../src/utils/accessRequests'
import styles from './AccessRequests.module.css'

type RequestAccessFormProps = {
  customers: CustomerSummary[]
  onSubmitted: () => Promise<void>
}

const defaultDuration = '8'

export default function RequestAccessForm({ customers, onSubmitted }: RequestAccessFormProps) {
  const [customerId, setCustomerId] = useState('')
  const [reason, setReason] = useState('')
  const [duration, setDuration] = useState(defaultDuration)
  const [error, setError] = useState('')
  const [success, setSuccess] = useState('')
  const [loading, setLoading] = useState(false)

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    setError('')
    setSuccess('')

    if (customerId === '') {
      setError('Choose a customer.')
      return
    }
    if (reason.trim() === '') {
      setError('Enter a reason.')
      return
    }

    setLoading(true)
    try {
      const request = await createAccessRequest({
        customerId: Number(customerId),
        reason: reason.trim(),
        durationInHours: Number(duration),
      })
      setSuccess(`Request for ${request.customerName} sent. A superuser will review it.`)
      setCustomerId('')
      setReason('')
      setDuration(defaultDuration)
      await onSubmitted()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not send the request.')
    } finally {
      setLoading(false)
    }
  }

  return (
    <Card title="Request access" titleId="request-access-title">
      <form onSubmit={handleSubmit}>
        <div className={styles.fields}>
          <DropDown id="request-customer" label="Customer" required value={customerId} disabled={loading || customers.length === 0} onChange={event => setCustomerId(event.target.value)}>
            <option value="">{customers.length === 0 ? 'No customers to request' : 'Choose a customer'}</option>
            {customers.map(customer => <option key={customer.id} value={customer.id}>{customer.name}</option>)}
          </DropDown>
          <TextField id="request-reason" label="Reason" required maxLength={500} placeholder="For example: weekend shift cover" value={reason} disabled={loading} onChange={event => setReason(event.target.value)} />
          <DropDown id="request-duration" label="Duration" value={duration} disabled={loading} onChange={event => setDuration(event.target.value)}>
            {durationOptions.map(option => <option key={option.hours} value={option.hours}>{option.label}</option>)}
          </DropDown>
        </div>
        <Message layout="text">{error}</Message>
        <Message tone="success" layout="text">{success}</Message>
        <p className={[textStyles.note, styles.help].join(' ')}>
          The duration starts when a superuser approves the request. Customers you can already open, or have an open request for, are not listed.
        </p>
        <Button type="submit" loading={loading} disabled={customers.length === 0}>
          {loading ? 'Sending…' : 'Send request'}
        </Button>
      </form>
    </Card>
  )
}
