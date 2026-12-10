'use client'

import { useState, useEffect } from 'react'
import Button from '../../../src/components/ui/Button'
import DropDown from '../../../src/components/ui/DropDown'
import styles from './page.module.css'
import { getUsers } from '../../../src/services/users'
import { getCustomers } from '../../../src/services/customers'
import { getCustomerAccess, grantAccess, revokeAccess } from '../../../src/services/customerAccess'
import type { User } from '../../../src/types/user'
import type { CustomerSummary } from '../../../src/types/customer'
import type { AccessLevel, OpenAccessRequest } from '../../../src/types/customerAccess'
import { approveAccessRequest, getAccessRequests, rejectAccessRequest } from '../../../src/services/accessRequests'
import { roleLabel } from '../../../src/types/roleLabels'

const accessLabels: Record<AccessLevel, string> = {
  NoAccess: 'No access',
  ReadOnly: 'Read only',
  FullAccess: 'Full access',
}

const accessBadges: Record<AccessLevel, string> = {
  NoAccess: styles.noAccessBadge,
  ReadOnly: styles.readOnlyBadge,
  FullAccess: styles.activeBadge,
}

export default function CustomerAccessPage() {
  const [users, setUsers] = useState<User[]>([])
  const [customers, setCustomers] = useState<CustomerSummary[]>([])
  const [accessList, setAccessList] = useState<CustomerSummary[]>([])
  const [requests, setRequests] = useState<OpenAccessRequest[]>([])
  const [busyRequestId, setBusyRequestId] = useState<number | null>(null)
  const [selectedUserId, setSelectedUserId] = useState<string | null>(null)
  const [editingCustomer, setEditingCustomer] = useState<number | null>(null)
  const [search, setSearch] = useState('')
  const [error, setError] = useState<string | null>(null)

  const selectedUser = users.find(user => user.id === selectedUserId)
  const visibleUsers = users.filter(user => user.name.toLowerCase().includes(search.toLowerCase()))

  useEffect(() => {
    async function loadData() {
      try {
        const [userData, customerData, requestData] = await Promise.all([getUsers(), getCustomers(), getAccessRequests()])
        const employees = userData.filter(user => user.role !== 'Customer')

        setUsers(employees)
        setCustomers(customerData)
        setRequests(requestData)

        if (employees.length > 0) {
          setSelectedUserId(employees[0].id)
        }
      } catch (error) {
        console.error('Failed to load page data:', error)
        setError('Could not load users and customers.')
      }
    }

    loadData()
  }, [])

  useEffect(() => {
    if (selectedUserId) {
      loadAccess(selectedUserId)
    }
  }, [selectedUserId])

  async function loadAccess(userId: string) {
    try {
      setAccessList(await getCustomerAccess(userId))
    } catch (error) {
      console.error('Failed to load customer access:', error)
      setError('Could not load customer access.')
    }
  }

  function hasAccess(customerId: number) {
    return accessList.some(item => item.id === customerId)
  }

  function selectUser(userId: string) {
    setSelectedUserId(userId)
    setEditingCustomer(null)
  }

  async function changeAccess(customerId: number, access: AccessLevel) {
    if (!selectedUserId) {
      return
    }

    try {
      if (access === 'NoAccess') {
        await revokeAccess(selectedUserId, customerId)
      } else {
        await grantAccess(selectedUserId, customerId)
      }

      await loadAccess(selectedUserId)
    } catch (error) {
      console.error('Failed to change customer access:', error)
      setError('Could not change customer access.')
    }

    setEditingCustomer(null)
  }

  // "2 hours", "Until end of year" or "Not specified".
  function durationText(request: OpenAccessRequest) {
    if (request.durationInHours !== null) {
      return `${request.durationInHours} hour${request.durationInHours === 1 ? '' : 's'}`
    }
    return request.durationNote ?? 'Not specified'
  }

  // Approve or reject, then reload the requests. After approving, the access list of the
  // selected user may have changed too, so that is reloaded as well.
  async function decide(request: OpenAccessRequest, approve: boolean) {
    setBusyRequestId(request.id)
    setError(null)
    try {
      if (approve) {
        await approveAccessRequest(request.id)
      } else {
        await rejectAccessRequest(request.id)
      }
      setRequests(await getAccessRequests())
      if (selectedUserId) {
        await loadAccess(selectedUserId)
      }
    } catch (error) {
      console.error('Failed to decide on the access request:', error)
      setError(error instanceof Error ? error.message : 'Could not decide on the access request.')
    } finally {
      setBusyRequestId(null)
    }
  }

  return (
    <main className={styles.main}>
      <div className={styles.pageHeader}>
        <h1>Customer access</h1>
        <p>Decide which customers a user can see. Access is requested and granted here instead of by email.</p>
      </div>

      {error && <p className={styles.empty}>{error}</p>}

      <section className={[styles.card, styles.requests].join(' ')} aria-labelledby="requests-heading">
        <div className={styles.cardHeader}>
          <div className={styles.cardTitle}>
            <h2 id="requests-heading">Open access requests</h2>
            <span className={styles.requestCount}>{requests.length}</span>
          </div>
        </div>
        {requests.length === 0 ? (
          <p className={styles.empty}>No open access requests.</p>
        ) : (
          <ul className={styles.requestList}>
            {requests.map(request => (
              <li key={request.id} className={styles.request}>
                <div>
                  <p>
                    <strong>{request.userName}</strong> <span className={styles.muted}>({roleLabel(request.userRole)})</span> requests access to <strong>{request.customerName}</strong>
                  </p>
                  <p className={styles.reason}>Reason: {request.reason} · Duration: {durationText(request)}</p>
                </div>
                <div className={styles.actions}>
                  <Button type="button" loading={busyRequestId === request.id} onClick={() => decide(request, true)}>Approve</Button>
                  <Button type="button" variant="secondary" disabled={busyRequestId === request.id} onClick={() => decide(request, false)}>Reject</Button>
                </div>
              </li>
            ))}
          </ul>
        )}
      </section>

      <div className={styles.layout}>
        <section className={styles.card} aria-labelledby="users-heading">
          <div className={styles.cardHeader}>
            <div className={styles.cardTitle}>
              <h2 id="users-heading">User</h2>
            </div>
          </div>
          <div className={styles.userSearch}>
            <input
              type="search"
              className={styles.search}
              placeholder="Search users"
              aria-label="Search users"
              value={search}
              onChange={event => setSearch(event.target.value)}
            />
          </div>
          <ul className={styles.userList}>
            {visibleUsers.map(user => (
              <li key={user.id}>
                <button
                  type="button"
                  className={[styles.userButton, user.id === selectedUserId && styles.selectedUser].filter(Boolean).join(' ')}
                  aria-pressed={user.id === selectedUserId}
                  onClick={() => selectUser(user.id)}
                >
                  <strong>{user.name}</strong>
                  <span>{user.roleName}</span>
                </button>
              </li>
            ))}
          </ul>
          {visibleUsers.length === 0 && <p className={styles.empty}>No users found.</p>}
        </section>

        <section className={styles.card} aria-labelledby="access-heading">
          <div className={styles.cardHeader}>
            <div className={styles.cardTitle}>
              <h2 id="access-heading">Access for {selectedUser?.name}</h2>
              <span className={styles.subtitle}>{selectedUser?.roleName}</span>
            </div>
            <Button type="button" aria-disabled="true">Add customer</Button>
          </div>
          <div className={styles.tableWrapper}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th>Customer</th>
                  <th>Access</th>
                  <th>Expires</th>
                  <th>Granted by</th>
                  <th><span className={styles.visuallyHidden}>Actions</span></th>
                </tr>
              </thead>
              <tbody>
                {customers.map(customer => {
                  const level: AccessLevel = hasAccess(customer.id) ? 'FullAccess' : 'NoAccess'

                  return (
                    <tr key={customer.id}>
                      <td className={styles.customerName}>{customer.name}</td>
                      <td>
                        {editingCustomer === customer.id ? (
                          <DropDown
                            aria-label={`Access to ${customer.name}`}
                            value={level}
                            onChange={event => changeAccess(customer.id, event.target.value as AccessLevel)}
                          >
                            <option value="NoAccess">{accessLabels.NoAccess}</option>
                            <option value="FullAccess">{accessLabels.FullAccess}</option>
                          </DropDown>
                        ) : (
                          <span className={accessBadges[level]}>{accessLabels[level]}</span>
                        )}
                      </td>
                      <td className={styles.muted}>–</td>
                      <td className={styles.muted}>–</td>
                      <td className={styles.editCell}>
                        {editingCustomer === customer.id ? (
                          <button type="button" className={styles.linkButton} onClick={() => setEditingCustomer(null)}>Done</button>
                        ) : (
                          <button type="button" className={styles.linkButton} onClick={() => setEditingCustomer(customer.id)} aria-label={`Edit access to ${customer.name}`}>Edit</button>
                        )}
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
          <div className={styles.cardFooter}>
            <p>Without access a user sees nothing of a customer: no alerts, cases, attachments or chat messages. Every change is logged in the audit log.</p>
          </div>
        </section>
      </div>
    </main>
  )
}
