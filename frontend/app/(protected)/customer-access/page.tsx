'use client'

import { useState, useEffect, useRef } from 'react'
import Badge, { type BadgeTone } from '../../../src/components/ui/Badge'
import Button from '../../../src/components/ui/Button'
import DropDown from '../../../src/components/ui/DropDown'
import Card from '../../../src/components/ui/Card'
import EmptyText from '../../../src/components/ui/EmptyText'
import Message from '../../../src/components/ui/Message'
import Page, { PageHeader } from '../../../src/components/ui/Page'
import SearchField from '../../../src/components/ui/SearchField'
import Table from '../../../src/components/ui/Table'
import textStyles from '../../../src/components/ui/Text.module.css'
import { LinkButton } from '../../../src/components/ui/TextLink'
import styles from './page.module.css'
import { getUsers } from '../../../src/services/users'
import { getCustomers } from '../../../src/services/customers'
import { getCustomerAccess, grantAccess, revokeAccess } from '../../../src/services/customerAccess'
import type { User } from '../../../src/types/user'
import type { CustomerSummary } from '../../../src/types/customer'
import type { AccessLevel, CustomerAccessGrant, GrantedAccessLevel, OpenAccessRequest } from '../../../src/types/customerAccess'
import { approveAccessRequest, getAccessRequests, rejectAccessRequest } from '../../../src/services/accessRequests'
import { durationText } from '../../../src/utils/accessRequests'
import { parseApiDate } from '../../../src/utils/dates'
import { roleLabel } from '../../../src/types/roleLabels'

const accessLabels: Record<AccessLevel, string> = {
  NoAccess: 'No access',
  ReadOnly: 'Read only',
  FullAccess: 'Full access',
}

const accessTones: Record<AccessLevel, BadgeTone> = {
  NoAccess: 'gray',
  ReadOnly: 'blue',
  FullAccess: 'green',
}

export default function CustomerAccessPage() {
  const [users, setUsers] = useState<User[]>([])
  const [customers, setCustomers] = useState<CustomerSummary[]>([])
  const [accessList, setAccessList] = useState<CustomerAccessGrant[]>([])
  const [editingLevel, setEditingLevel] = useState<AccessLevel>('ReadOnly')
  const [requestLevels, setRequestLevels] = useState<Record<number, GrantedAccessLevel>>({})
  const [loadingPage, setLoadingPage] = useState(true)
  const [loadingAccess, setLoadingAccess] = useState(false)
  const [savingAccess, setSavingAccess] = useState(false)
  const [requests, setRequests] = useState<OpenAccessRequest[]>([])
  const [busyRequestId, setBusyRequestId] = useState<number | null>(null)
  const [selectedUserId, setSelectedUserId] = useState<string | null>(null)
  const [editingCustomer, setEditingCustomer] = useState<number | null>(null)
  const [search, setSearch] = useState('')
  const [pageError, setPageError] = useState<string | null>(null)
  const [requestError, setRequestError] = useState<string | null>(null)
  const [accessLoadError, setAccessLoadError] = useState<string | null>(null)
  const [accessActionError, setAccessActionError] = useState<string | null>(null)
  const selectedUserIdRef = useRef<string | null>(null)
  const accessRequestIdRef = useRef(0)

  const selectedUser = users.find(user => user.id === selectedUserId)
  const selectedIsSuperuser = selectedUser?.role === 'Superuser'
  const visibleUsers = users.filter(user => user.name.toLowerCase().includes(search.toLowerCase()))

  useEffect(() => {
    let active = true

    async function loadData() {
      setLoadingPage(true)
      setPageError(null)
      try {
        const [userData, customerData, requestData] = await Promise.all([getUsers(), getCustomers(), getAccessRequests()])
        if (!active) {
          return
        }
        const employees = userData.filter(user => user.role !== 'Customer')

        setUsers(employees)
        setCustomers(customerData)
        setRequests(requestData)

        if (employees.length > 0) {
          selectedUserIdRef.current = employees[0].id
          setLoadingAccess(true)
          setSelectedUserId(employees[0].id)
        }
      } catch (error) {
        if (!active) {
          return
        }
        console.error('Failed to load page data:', error)
        setPageError(error instanceof Error ? error.message : 'Could not load users and customers.')
      } finally {
        if (active) {
          setLoadingPage(false)
        }
      }
    }

    loadData()

    return () => {
      active = false
    }
  }, [])

  useEffect(() => {
    selectedUserIdRef.current = selectedUserId
    if (!selectedUserId) {
      accessRequestIdRef.current += 1
      setAccessList([])
      setAccessLoadError(null)
      setLoadingAccess(false)
      return
    }

    setAccessList([])
    setAccessLoadError(null)
    void loadAccess(selectedUserId)

    return () => {
      accessRequestIdRef.current += 1
    }
  }, [selectedUserId])

  async function loadAccess(userId: string) {
    if (selectedUserIdRef.current !== userId) {
      return
    }
    const requestId = ++accessRequestIdRef.current
    setLoadingAccess(true)
    setAccessLoadError(null)

    try {
      const data = await getCustomerAccess(userId)
      if (accessRequestIdRef.current !== requestId || selectedUserIdRef.current !== userId) {
        return
      }
      setAccessList(data)
    } catch (error) {
      if (accessRequestIdRef.current !== requestId || selectedUserIdRef.current !== userId) {
        return
      }
      console.error('Failed to load customer access:', error)
      setAccessLoadError(error instanceof Error ? error.message : 'Could not load customer access.')
    } finally {
      if (accessRequestIdRef.current === requestId && selectedUserIdRef.current === userId) {
        setLoadingAccess(false)
      }
    }
  }

  function selectUser(userId: string) {
    if (savingAccess) {
      return
    }
    if (userId === selectedUserId) {
      if (accessLoadError) {
        void loadAccess(userId)
      }
      return
    }
    selectedUserIdRef.current = userId
    accessRequestIdRef.current += 1
    setSelectedUserId(userId)
    setAccessList([])
    setAccessLoadError(null)
    setAccessActionError(null)
    setEditingCustomer(null)
    setLoadingAccess(true)
  }

  async function changeAccess(customerId: number, access: AccessLevel) {
    if (!selectedUserId || savingAccess) {
      return
    }

    const userId = selectedUserId
    setSavingAccess(true)
    setAccessActionError(null)
    try {
      if (access === 'NoAccess') {
        await revokeAccess(userId, customerId)
      } else {
        await grantAccess(userId, customerId, access)
      }

      setEditingCustomer(null)
      await loadAccess(userId)
    } catch (error) {
      console.error('Failed to change customer access:', error)
      setAccessActionError(error instanceof Error ? error.message : 'Could not change customer access.')
    } finally {
      setSavingAccess(false)
    }
  }

  // Approve or reject, then reload the requests. After approving, the access list of the
  // selected user may have changed too, so that is reloaded as well.
  async function decide(request: OpenAccessRequest, approve: boolean) {
    if (busyRequestId !== null || savingAccess) {
      return
    }
    setBusyRequestId(request.id)
    setRequestError(null)
    try {
      if (approve) {
        await approveAccessRequest(request.id, requestLevels[request.id] ?? 'ReadOnly')
      } else {
        await rejectAccessRequest(request.id)
      }
      setRequests(await getAccessRequests())
      if (selectedUserIdRef.current) {
        await loadAccess(selectedUserIdRef.current)
      }
    } catch (error) {
      console.error('Failed to decide on the access request:', error)
      setRequestError(error instanceof Error ? error.message : 'Could not decide on the access request.')
    } finally {
      setBusyRequestId(null)
    }
  }

  return (
    <Page>
      <PageHeader
        title="Customer access"
        description="Decide which customers a user can see. Access is requested and granted here instead of by email."
      />

      <Message>{pageError}</Message>

      <Card
        title="Open access requests"
        titleId="requests-heading"
        badge={<Badge count tone="yellow">{requests.length}</Badge>}
        tone="yellow"
        flush
      >
        <Message layout="inset">{requestError}</Message>
        {loadingPage ? (
          <EmptyText>Loading open access requests…</EmptyText>
        ) : pageError ? null : requests.length === 0 ? (
          <EmptyText>No open access requests.</EmptyText>
        ) : (
          <ul className={styles.requestList}>
            {requests.map(request => (
              <li key={request.id} className={styles.request}>
                <div>
                  <p>
                    <strong>{request.userName}</strong> <span className={textStyles.muted}>({roleLabel(request.userRole)})</span> requests access to <strong>{request.customerName}</strong>
                  </p>
                  <p className={styles.reason}>Reason: {request.reason} · Duration: {durationText(request)}</p>
                </div>
                <div className={styles.actions}>
                  <DropDown
                    aria-label={`Approval access level for ${request.userName} to ${request.customerName}`}
                    value={requestLevels[request.id] ?? 'ReadOnly'}
                    loading={busyRequestId === request.id}
                    disabled={busyRequestId !== null || savingAccess}
                    onChange={event => setRequestLevels(current => ({ ...current, [request.id]: event.target.value as GrantedAccessLevel }))}
                  >
                    <option value="ReadOnly">Read only</option>
                    <option value="FullAccess">Full access</option>
                  </DropDown>
                  <Button type="button" loading={busyRequestId === request.id} disabled={busyRequestId !== null || savingAccess} onClick={() => decide(request, true)}>Approve</Button>
                  <Button type="button" variant="secondary" disabled={busyRequestId !== null || savingAccess} onClick={() => decide(request, false)}>Reject</Button>
                </div>
              </li>
            ))}
          </ul>
        )}
      </Card>

      <div className={styles.layout}>
        <Card title="User" titleId="users-heading" flush>
          <div className={styles.userSearch}>
            <SearchField
              placeholder="Search users"
              aria-label="Search users"
              value={search}
              disabled={loadingPage}
              onChange={event => setSearch(event.target.value)}
            />
          </div>
          {loadingPage ? (
            <EmptyText>Loading users…</EmptyText>
          ) : pageError ? null : visibleUsers.length === 0 ? (
            <EmptyText>No users found.</EmptyText>
          ) : (
            <ul className={styles.userList}>
              {visibleUsers.map(user => (
                <li key={user.id}>
                  <button
                    type="button"
                    className={[styles.userButton, user.id === selectedUserId && styles.selectedUser].filter(Boolean).join(' ')}
                    aria-pressed={user.id === selectedUserId}
                    disabled={savingAccess}
                    onClick={() => selectUser(user.id)}
                  >
                    <strong>{user.name}</strong>
                    <span>{user.roleName}</span>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </Card>

        <Card
          title={selectedUser ? `Access for ${selectedUser.name}` : 'Customer access'}
          titleId="access-heading"
          subtitle={selectedUser && (selectedIsSuperuser ? `${selectedUser.roleName} · All customers - granted by role` : selectedUser.roleName)}
          flush
        >
          <Message layout="inset">{accessLoadError}</Message>
          <Message layout="inset">{accessActionError}</Message>
          {loadingPage || loadingAccess ? (
            <EmptyText>Loading customer access…</EmptyText>
          ) : pageError || accessLoadError ? null : !selectedUser ? (
            <EmptyText>Select a user to manage customer access.</EmptyText>
          ) : (
            <Table minWidth={460}>
              <thead>
                <tr>
                  <th>Customer</th>
                  <th>Access</th>
                  <th>Expires</th>
                  <th>Granted by</th>
                  <th><span className={textStyles.visuallyHidden}>Actions</span></th>
                </tr>
              </thead>
              <tbody>
                {customers.length === 0 ? (
                  <tr role="row">
                    <td role="cell" colSpan={5} className={textStyles.muted}>No customers available.</td>
                  </tr>
                ) : (
                  customers.map(customer => {
                    const grant = selectedIsSuperuser ? undefined : accessList.find(item => item.id === customer.id)
                    const level: AccessLevel = selectedIsSuperuser ? 'FullAccess' : grant?.accessLevel ?? 'NoAccess'

                    return (
                      <tr role="row" key={customer.id}>
                        <td role="cell" data-label="Customer" className={styles.customerName}>{customer.name}</td>
                        <td role="cell" data-label="Access">
                          {editingCustomer === customer.id ? (
                            <DropDown
                              aria-label={`Access to ${customer.name}`}
                              value={editingLevel}
                              loading={savingAccess}
                              disabled={busyRequestId !== null}
                              onChange={event => setEditingLevel(event.target.value as AccessLevel)}
                            >
                              {grant && <option value="NoAccess">{accessLabels.NoAccess}</option>}
                              <option value="ReadOnly">{accessLabels.ReadOnly}</option>
                              <option value="FullAccess">{accessLabels.FullAccess}</option>
                            </DropDown>
                          ) : (
                            <Badge tone={accessTones[level]}>{accessLabels[level]}</Badge>
                          )}
                        </td>
                        <td role="cell" data-label="Expires" className={textStyles.muted}>{grant?.expiresAt ? new Date(parseApiDate(grant.expiresAt)).toLocaleString('en-GB') : 'No expiry'}</td>
                        <td role="cell" data-label="Granted by" className={textStyles.muted}>{selectedIsSuperuser ? 'Superuser role' : grant?.grantedByName ?? 'Unknown'}</td>
                        <td role="cell" data-label="Actions" className={styles.editCell}>
                          {!selectedUser || selectedIsSuperuser ? null : editingCustomer === customer.id ? (
                            <>
                              <Button type="button" loading={savingAccess} disabled={busyRequestId !== null} onClick={() => changeAccess(customer.id, editingLevel)}>Save</Button>
                              <LinkButton disabled={savingAccess} onClick={() => setEditingCustomer(null)}>Cancel</LinkButton>
                            </>
                          ) : (
                            <Button variant="secondary" size="small" disabled={savingAccess || loadingAccess || busyRequestId !== null} onClick={() => { setEditingCustomer(customer.id); setEditingLevel(grant?.accessLevel ?? 'ReadOnly') }} aria-label={`Edit access to ${customer.name}`}>Edit</Button>
                          )}
                        </td>
                      </tr>
                    )
                  })
                )}
              </tbody>
            </Table>
          )}
          <p className={[textStyles.note, styles.cardNote].join(' ')}>
              {selectedIsSuperuser
                ? 'Superusers have access to all customers. Their access comes from the role and cannot be changed per customer.'
                : 'Without access a user sees nothing of a customer: no alerts, cases, attachments or chat messages. Every change is logged in the audit log.'}
          </p>
        </Card>
      </div>
    </Page>
  )
}
