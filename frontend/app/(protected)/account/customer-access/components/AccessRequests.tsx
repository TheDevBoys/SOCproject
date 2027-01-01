'use client'

import { useCallback, useEffect, useState } from 'react'
import Button from '../../../../../src/components/ui/Button'
import Card from '../../../../../src/components/ui/Card'
import Message from '../../../../../src/components/ui/Message'
import { useAuth } from '../../../../../src/hooks/useAuth'
import { getMyAccessRequests, getMyCustomers, getRequestableCustomers } from '../../../../../src/services/accessRequests'
import type { MyCustomerAccess, OpenAccessRequest } from '../../../../../src/types/customerAccess'
import type { CustomerSummary } from '../../../../../src/types/customer'
import { canRequestAccess } from '../../../../../src/utils/accessRequests'
import MyCustomers from './MyCustomers'
import MyRequests from './MyRequests'
import RequestAccessForm from './RequestAccessForm'
import styles from './AccessRequests.module.css'

export default function AccessRequests() {
  const { user } = useAuth()

  if (!user) return null

  // The tab is hidden for these users; this covers someone who types the URL.
  if (!canRequestAccess(user.role)) {
    return (
      <Card title="Customer access" titleId="customer-access-title">
        <p className={styles.text}>
          {user.role === 'Superuser'
            ? 'You already have access to all customers, so there is nothing to request.'
            : 'Access requests are only available to SOC employees.'}
        </p>
      </Card>
    )
  }

  return <EmployeeRequests />
}

function EmployeeRequests() {
  const [customers, setCustomers] = useState<CustomerSummary[]>([])
  const [myCustomers, setMyCustomers] = useState<MyCustomerAccess[]>([])
  const [requests, setRequests] = useState<OpenAccessRequest[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  const load = useCallback(async () => {
    setError(null)
    try {
      const [customerData, myCustomerData, requestData] = await Promise.all([
        getRequestableCustomers(),
        getMyCustomers(),
        getMyAccessRequests(),
      ])
      setCustomers(customerData)
      setMyCustomers(myCustomerData)
      setRequests(requestData)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load your access requests.')
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    void load()
  }, [load])

  if (loading) {
    return <p className={styles.text} role="status">Loading access requests…</p>
  }

  return (
    <>
      {error && (
        <Message>
          <div className={styles.loadError}>
            {error}
            <Button variant="secondary" onClick={() => void load()}>Try again</Button>
          </div>
        </Message>
      )}
      <div className={styles.grid}>
        <RequestAccessForm customers={customers} onSubmitted={load} />
        <div className={styles.column}>
          <MyCustomers customers={myCustomers} />
          <MyRequests requests={requests} />
        </div>
      </div>
    </>
  )
}
