'use client'

import { Suspense, useState, useEffect } from 'react'
import { useRouter, useSearchParams } from 'next/navigation'
import { useTopbarTitle } from '../../../src/components/layout/PageTopbar'
import Badge, { type BadgeTone } from '../../../src/components/ui/Badge'
import Button from '../../../src/components/ui/Button'
import Card from '../../../src/components/ui/Card'
import CaseLink from '../../../src/components/ui/CaseLink'
import DetailList from '../../../src/components/ui/DetailList'
import EmptyText from '../../../src/components/ui/EmptyText'
import Message from '../../../src/components/ui/Message'
import Page, { PageHeader } from '../../../src/components/ui/Page'
import Pagination from '../../../src/components/ui/Pagination'
import SearchField from '../../../src/components/ui/SearchField'
import SeverityBadge from '../../../src/components/ui/SeverityBadge'
import DropDown from '../../../src/components/ui/DropDown'
import FilterPanel from '../../../src/components/ui/FilterPanel'
import Table from '../../../src/components/ui/Table'
import textStyles from '../../../src/components/ui/Text.module.css'
import TextField from '../../../src/components/ui/TextField'
import { LinkButton } from '../../../src/components/ui/TextLink'
import SlaBadge from '../../../src/components/sla/SlaBadge'
import styles from './page.module.css'
import { assignAlert, closeAlertAsFalsePositive, getAlert, getAlertObservables, getAlerts, getAlertSources, linkAlert, promoteAlert } from '../../../src/services/alerts'
import { useAuth } from '../../../src/hooks/useAuth'
import { usePermission } from '../../../src/hooks/usePermission'
import { getCustomers } from '../../../src/services/customers'
import type { Alert, AlertFilters, AlertStatus } from '../../../src/types/alert'
import type { Observable } from '../../../src/types/caseWork'
import type { CustomerSummary } from '../../../src/types/customer'
import { formatAge, formatShortDateTime, parseApiDate, refreshMs } from '../../../src/utils/dates'
import { formatNumber } from '../../../src/utils/numbers'

/* =========================
   Types
========================= */

const statusTones: Record<AlertStatus, BadgeTone> = {
  New: 'outline',
  'In triage': 'purple',
  Promoted: 'blue',
  Linked: 'blue',
  FalsePositive: 'gray',
}

const statusLabels: Record<AlertStatus, string> = {
  New: 'New',
  'In triage': 'In triage',
  Promoted: 'Promoted to case',
  Linked: 'Linked to case',
  FalsePositive: 'False positive',
}

const defaultFilters: AlertFilters = {
  customerId: 'all',
  severity: 'all',
  source: 'all',
  status: 'open',
  from: '',
  to: '',
  search: '',
  sort: 'priority',
  page: 1,
}


const alertCode = (id: number) => `ALR-${id}`

const isOpen = (alert: Alert) => alert.status === 'New' || alert.status === 'In triage'

/* =========================
   Page
========================= */

export default function AlertQueuePage() {
  return (
    <Suspense>
      <AlertQueue />
    </Suspense>
  )
}

function AlertQueue() {
  const router = useRouter()
  const alertId = useSearchParams().get('alert')
  const [openAlert, setOpenAlert] = useState<Alert | null>(null)
  const [filters, setFilters] = useState<AlertFilters>(defaultFilters)
  const [now, setNow] = useState(Date.now())

  useTopbarTitle(openAlert ? `Alert queue / ${alertCode(openAlert.id)}` : null)

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(timer)
  }, [])

  useEffect(() => {
    if (!alertId) return

    getAlert(Number(alertId))
      .then(setOpenAlert)
      .catch(() => router.replace('/alert-queue'))
  }, [alertId, router])

  const openAlertId = openAlert?.id
  useEffect(() => {
    if (openAlertId === undefined) return
    const timer = setInterval(() => {
      getAlert(openAlertId)
        .then(fresh => setOpenAlert(current => current?.id === fresh.id ? fresh : current))
        .catch(() => undefined)
    }, refreshMs)
    return () => clearInterval(timer)
  }, [openAlertId])

  const closeAlert = () => {
    setOpenAlert(null)
    if (alertId) router.replace('/alert-queue')
  }

  return (
    <Page>
      {openAlert ? (
        <AlertDetailView alert={openAlert} now={now} onBack={closeAlert} onChanged={setOpenAlert} />
      ) : (
        <AlertListView filters={filters} setFilters={setFilters} now={now} onOpen={setOpenAlert} />
      )}
    </Page>
  )
}

/* =========================
   Screen 1: alert list
========================= */

type AlertListViewProps = {
  filters: AlertFilters
  setFilters: (filters: AlertFilters) => void
  now: number
  onOpen: (alert: Alert) => void
}

function AlertListView({ filters, setFilters, now, onOpen }: AlertListViewProps) {
  const [alerts, setAlerts] = useState<Alert[]>([])
  const [totalCount, setTotalCount] = useState(0)
  const [pageSize, setPageSize] = useState(50)
  const [customers, setCustomers] = useState<CustomerSummary[]>([])
  const [customersError, setCustomersError] = useState('')
  const [sources, setSources] = useState<string[]>([])
  const [sourcesError, setSourcesError] = useState('')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [lastUpdate, setLastUpdate] = useState('')
  const [selected, setSelected] = useState<number[]>([])
  // Raising this number reloads the list, for example after a bulk action.
  const [reloadKey, setReloadKey] = useState(0)
  const [bulkBusy, setBulkBusy] = useState(false)
  const [bulkError, setBulkError] = useState('')
  const { user } = useAuth()
  const canTriage = usePermission('alert.triage')
  const canReadCustomers = usePermission('customer.read')

  useEffect(() => {
    if (!canReadCustomers) {
      setCustomers([])
      setCustomersError('')
      return
    }

    let cancelled = false
    setCustomersError('')
    getCustomers()
      .then(data => {
        if (!cancelled) {
          setCustomers(data)
          setCustomersError('')
        }
      })
      .catch(() => {
        if (!cancelled) {
          setCustomers([])
          setCustomersError('Could not load customers.')
        }
      })

    return () => {
      cancelled = true
    }
  }, [canReadCustomers])

  useEffect(() => {
    let cancelled = false
    getAlertSources()
      .then(data => {
        if (!cancelled) setSources(data)
      })
      .catch(() => {
        if (!cancelled) setSourcesError('Could not load sources.')
      })

    return () => {
      cancelled = true
    }
  }, [])

  useEffect(() => {
    let cancelled = false
    setLoading(true)
    setError('')

    const timer = setTimeout(async () => {
      try {
        const result = await getAlerts({ ...filters, search: filters.search.trim() })
        if (cancelled) return
        setAlerts(result.items)
        setTotalCount(result.totalCount)
        setPageSize(result.pageSize)
        setLastUpdate(new Date().toLocaleTimeString('nl-NL'))
        setSelected([])
        setError('')
      } catch {
        if (cancelled) return
        setAlerts([])
        setTotalCount(0)
        setSelected([])
        setError('Could not load alerts. Try again later.')
      } finally {
        if (!cancelled) {
          setLoading(false)
        }
      }
    }, 300)

    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [filters, reloadKey])

  useEffect(() => {
    if (loading || bulkBusy) return
    let cancelled = false
    const timer = setInterval(() => {
      getAlerts({ ...filters, search: filters.search.trim() })
        .then(result => {
          if (cancelled) return
          setAlerts(result.items)
          setTotalCount(result.totalCount)
          setSelected(current => current.filter(id => result.items.some(item => item.id === id)))
          setLastUpdate(new Date().toLocaleTimeString('nl-NL'))
          setError('')
        })
        .catch(() => undefined)
    }, refreshMs)

    return () => {
      cancelled = true
      clearInterval(timer)
    }
  }, [filters, loading, bulkBusy])

  const changeFilter = (key: Exclude<keyof AlertFilters, 'page'>, value: string) => {
    setFilters({ ...filters, [key]: value, page: 1 })
  }

  const activeFilterCount = (['customerId', 'severity', 'source', 'status', 'from', 'to'] as const)
    .filter(key => filters[key] !== defaultFilters[key]).length
  const firstShown = totalCount === 0 || alerts.length === 0 ? 0 : (filters.page - 1) * pageSize + 1
  const lastShown = totalCount === 0 || alerts.length === 0 ? 0 : (filters.page - 1) * pageSize + alerts.length
  const hasNextPage = filters.page * pageSize < totalCount

  // Runs one action for every selected alert, one after the other, then reloads the list.
  // Alerts that fail (for example already linked) are counted and reported.
  const runBulk = async (action: (id: number) => Promise<unknown>, confirmText?: string) => {
    if (!canTriage || selected.some(id => !alerts.find(alert => alert.id === id)?.canModify)) return
    if (confirmText && !window.confirm(confirmText)) return
    setBulkBusy(true)
    let failed = 0
    for (const id of selected) {
      try {
        await action(id)
      } catch {
        failed++
      }
    }
    setBulkBusy(false)
    setBulkError(failed > 0 ? `${failed} of ${selected.length} alerts could not be changed.` : '')
    setReloadKey(key => key + 1)
  }

  const toggleSelected = (id: number) => {
    setSelected(current =>
      current.includes(id) ? current.filter(item => item !== id) : [...current, id],
    )
  }

  return (
    <>
      <PageHeader
        title="Alert queue"
        description={`${formatNumber(totalCount)} ${filters.status === 'open' ? 'open alerts' : 'alerts'}. Sorted by severity, score and arrival time.`}
      >
        <span className={styles.live}>
          <span className={styles.liveDot} aria-hidden="true" />
          {error ? 'Update failed' : loading || !lastUpdate ? 'Loading' : `Live, last update ${lastUpdate}`}
        </span>
      </PageHeader>

      <Card label="Filter alerts">
        <div className={styles.filters}>
          <SearchField
            id="alert-search"
            label="Search"
            placeholder="Title, host or alert number"
            value={filters.search}
            onChange={event => changeFilter('search', event.target.value)}
            containerClassName={styles.searchFilter}
          />
          <FilterPanel activeCount={activeFilterCount} hasError={Boolean(customersError || sourcesError)}>
            {canReadCustomers && (
              <DropDown
                id="alert-customer"
                label="Customer"
                value={filters.customerId}
                disabled={Boolean(customersError)}
                error={customersError || undefined}
                onChange={event => changeFilter('customerId', event.target.value)}
              >
                <option value="all">All assigned ({customers.length})</option>
                {customers.map(customer => (
                  <option key={customer.id} value={customer.id}>{customer.name}</option>
                ))}
              </DropDown>
            )}
            <DropDown id="alert-severity" label="Severity" value={filters.severity} onChange={event => changeFilter('severity', event.target.value)}>
              <option value="all">All</option>
              <option value="Critical">Critical</option>
              <option value="High">High</option>
              <option value="Medium">Medium</option>
              <option value="Low">Low</option>
            </DropDown>
            <DropDown
              id="alert-source"
              label="Source"
              value={filters.source}
              disabled={Boolean(sourcesError)}
              error={sourcesError || undefined}
              onChange={event => changeFilter('source', event.target.value)}
            >
              <option value="all">All</option>
              {sources.map(source => (
                <option key={source} value={source}>{source}</option>
              ))}
            </DropDown>
            <DropDown id="alert-status" label="Status" value={filters.status} onChange={event => changeFilter('status', event.target.value)}>
              <option value="open">Open (new + in triage)</option>
              <option value="New">New</option>
              <option value="In triage">In triage</option>
              <option value="Promoted">Promoted to case</option>
              <option value="Linked">Linked to case</option>
              <option value="FalsePositive">False positive</option>
            </DropDown>
            <TextField id="alert-from" label="Received from" type="date" value={filters.from} max={filters.to || undefined} onChange={event => changeFilter('from', event.target.value)} />
            <TextField id="alert-to" label="Received until" type="date" value={filters.to} min={filters.from || undefined} onChange={event => changeFilter('to', event.target.value)} />
            <DropDown id="alert-sort" label="Sort" value={filters.sort} onChange={event => changeFilter('sort', event.target.value)}>
              <option value="priority">Priority</option>
              <option value="received">Newest first</option>
            </DropDown>
          </FilterPanel>
        </div>
      </Card>

      {!loading && !error && selected.length > 0 && (
        <section className={styles.bulkBar} aria-label="Bulk actions">
          <strong>{selected.length} selected</strong>
          {canTriage ? (
            <>
              <Button
                size="small"
                loading={bulkBusy}
                onClick={() => runBulk(id => promoteAlert(id), `Promote ${selected.length} alerts? Each alert becomes its own case.`)}
              >
                Promote to case
              </Button>
              <Button
                variant="secondary"
                size="small"
                disabled={bulkBusy || !user}
                onClick={() => user && runBulk(id => assignAlert(id, user.id))}
              >
                Assign to me
              </Button>
              <Button
                variant="secondary"
                size="small"
                disabled={bulkBusy}
                onClick={() => runBulk(id => closeAlertAsFalsePositive(id), `Close ${selected.length} alerts as false positive?`)}
              >
                Close as false positive
              </Button>
            </>
          ) : (
            <span className={styles.bulkNote}>You do not have permission to triage alerts.</span>
          )}
          <span className={styles.bulkNote}>Every action is recorded per alert in the audit log.</span>
        </section>
      )}

      <Message>{bulkError}</Message>

      <Card label="Open alerts" flush>
        <Table label="Open alerts table" minWidth={900} className={styles.queueTable}>
          <thead>
            <tr>
              <th scope="col"><span className={textStyles.visuallyHidden}>Select</span></th>
              <th scope="col">Severity · score</th>
              <th scope="col">Alert</th>
              <th scope="col">Customer</th>
              <th scope="col">Received</th>
              <th scope="col">SLA</th>
              <th scope="col">Assigned</th>
              <th scope="col">Status</th>
            </tr>
          </thead>
          <tbody>
            {loading ? (
              <tr role="row">
                <td role="cell" colSpan={8} className={styles.emptyRow}>
                  Loading alerts...
                </td>
              </tr>
            ) : error ? (
              <tr role="row">
                <td colSpan={8} className={styles.emptyRow} role="alert">
                  {error}
                </td>
              </tr>
            ) : alerts.length === 0 ? (
              <tr role="row">
                <td role="cell" colSpan={8} className={styles.emptyRow}>
                  No alerts match these filters.
                </td>
              </tr>
            ) : (
              alerts.map(alert => (
                <tr role="row" key={alert.id} className={selected.includes(alert.id) ? styles.selectedRow : undefined}>
                  <td role="cell" data-label="Select">
                    <label className={styles.checkboxTarget}>
                      <input
                        type="checkbox"
                        className={styles.checkbox}
                        checked={selected.includes(alert.id)}
                        disabled={!canTriage || !alert.canModify || bulkBusy}
                        onChange={() => toggleSelected(alert.id)}
                        aria-label={`Select ${alert.title}`}
                      />
                    </label>
                  </td>
                  <td role="cell" data-label="Severity">
                    <span className={styles.severityCell}>
                      <SeverityBadge severity={alert.severity} />
                      <span className={styles.score}>{alert.score}</span>
                    </span>
                  </td>
                  <td role="cell" data-label="Alert">
                    <LinkButton onClick={() => onOpen(alert)}>
                      {alert.title}
                    </LinkButton>
                    <span className={styles.subText}>{alertCode(alert.id)} · {alert.source} · {alert.sourceDetail}</span>
                  </td>
                  <td role="cell" data-label="Customer">{alert.customerName}</td>
                  <td role="cell" data-label="Received">
                    {formatShortDateTime(alert.timestamp, now)}
                    <span className={styles.subText}>{formatAge(alert.timestamp, now)}</span>
                  </td>
                  <td role="cell" data-label="SLA"><SlaBadge sla={alert.sla} now={now} /></td>
                  <td role="cell" data-label="Assigned" className={alert.assignedUserName ? undefined : textStyles.muted}>{alert.assignedUserName ?? 'Unassigned'}</td>
                  <td role="cell" data-label="Status">
                    <Badge tone={statusTones[alert.status]}>{statusLabels[alert.status]}</Badge>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </Table>
        <Pagination
          hasPrevious={!loading && filters.page > 1}
          hasNext={!loading && hasNextPage}
          onPrevious={() => setFilters({ ...filters, page: filters.page - 1 })}
          onNext={() => setFilters({ ...filters, page: filters.page + 1 })}
        >
          Showing {firstShown}–{lastShown} of {formatNumber(totalCount)} alerts
        </Pagination>
      </Card>
    </>
  )
}

/* =========================
   Screen 2: alert detail
========================= */

type AlertDetailViewProps = {
  alert: Alert
  now: number
  onBack: () => void
  // Called with the updated alert after an action, so the screen shows the new state.
  onChanged: (alert: Alert) => void
}

function AlertDetailView({ alert, now, onBack, onChanged }: AlertDetailViewProps) {
  const router = useRouter()
  const { user } = useAuth()
  const canTriage = usePermission('alert.triage') && alert.canModify
  const [busy, setBusy] = useState(false)
  const [actionError, setActionError] = useState<string | null>(null)
  const [related, setRelated] = useState<Alert[]>([])
  const [relatedLoading, setRelatedLoading] = useState(true)
  const [relatedError, setRelatedError] = useState('')
  const [observables, setObservables] = useState<Observable[] | null>(null)
  const [observablesError, setObservablesError] = useState('')

  useEffect(() => {
    let cancelled = false
    setObservables(null)
    setObservablesError('')
    getAlertObservables(alert.id)
      .then(data => {
        if (!cancelled) setObservables(data)
      })
      .catch(() => {
        if (!cancelled) setObservablesError('Could not load observables.')
      })
    return () => {
      cancelled = true
    }
  }, [alert.id])

  // Other alerts of the same customer, newest first: helps to see if this is part of a bigger attack.
  useEffect(() => {
    let cancelled = false
    setRelated([])
    setRelatedLoading(true)
    setRelatedError('')
    getAlerts({
      customerId: String(alert.customerId),
      severity: 'all',
      source: 'all',
      status: 'all',
      from: '',
      to: '',
      search: '',
      sort: 'received',
      page: 1,
    })
      .then(result => {
        if (!cancelled) {
          setRelated(result.items.filter(item => item.id !== alert.id).slice(0, 5))
          setRelatedError('')
        }
      })
      .catch(() => {
        if (!cancelled) {
          setRelated([])
          setRelatedError('Could not load related alerts.')
        }
      })
      .finally(() => {
        if (!cancelled) {
          setRelatedLoading(false)
        }
      })
    return () => {
      cancelled = true
    }
  }, [alert.id, alert.customerId])

  const open = isOpen(alert)
  const assignedToMe = alert.assignedUserId !== null && alert.assignedUserId === user?.id

  // Runs one action and shows the updated alert, or the error from the backend.
  async function run(action: () => Promise<Alert>) {
    setBusy(true)
    setActionError(null)
    try {
      const updated = await action()
      onChanged(updated)
      return updated
    } catch (err) {
      setActionError(err instanceof Error ? err.message : 'The action failed.')
      return null
    } finally {
      setBusy(false)
    }
  }

  async function promote() {
    const updated = await run(() => promoteAlert(alert.id))
    // The new case opens right away, so the analyst can start working on it.
    if (updated?.ticketId) router.push(`/cases/${updated.ticketId}`)
  }

  function link() {
    const answer = window.prompt('Link this alert to which case? Enter the case number, for example CASE-0012.')
    if (answer === null) return
    const ticketId = Number(answer.trim().replace(/^case-/i, ''))
    if (!Number.isInteger(ticketId) || ticketId <= 0) {
      setActionError('Enter a case number, for example CASE-0012.')
      return
    }
    void run(() => linkAlert(alert.id, ticketId))
  }

  function closeAsFalsePositive() {
    if (!window.confirm(`Close ${alertCode(alert.id)} as false positive?`)) return
    void run(() => closeAlertAsFalsePositive(alert.id))
  }

  function toggleAssign() {
    if (!user) return
    void run(() => assignAlert(alert.id, assignedToMe ? null : user.id))
  }

  const properties = [
    { label: 'Customer', value: alert.customerName },
    { label: 'Assigned', value: alert.assignedUserName ?? 'Unassigned' },
    { label: 'Received', value: `${formatShortDateTime(alert.timestamp, now)} (${formatAge(alert.timestamp, now)})` },
    { label: 'Priority', value: `${alert.score} of 100` },
  ]

  return (
    <>
      <div className={textStyles.note}>
        <LinkButton onClick={onBack}>
        ← Back to alert queue
        </LinkButton>
      </div>

      {/* Alert header */}
      <Card label={alert.title} className={styles.alertHeader}>
        <div className={styles.alertHeaderTop}>
          <div className={styles.alertMeta}>
            <SeverityBadge severity={alert.severity} />
            <Badge tone={statusTones[alert.status]}>{statusLabels[alert.status]}</Badge>
            <span className={textStyles.mono}>{alertCode(alert.id)}</span>
            <span>{alert.customerName} · source: {alert.source} · {alert.sourceDetail}</span>
          </div>
        </div>
        <h1>{alert.title}</h1>
        {/* Triage actions: only for open alerts and users with alert.triage. */}
        {canTriage && open && (
          <div className={styles.actions}>
            <Button loading={busy} onClick={promote}>Promote to case</Button>
            <Button variant="secondary" disabled={busy} onClick={link}>Link to existing case</Button>
            <Button variant="secondary" disabled={busy} onClick={closeAsFalsePositive}>Close as false positive</Button>
            <Button variant="secondary" disabled={busy} onClick={toggleAssign}>{assignedToMe ? 'Unassign' : 'Assign to me'}</Button>
          </div>
        )}
        <Message>{actionError}</Message>
        {alert.ticketId && (
          <p className={textStyles.note}>
            This alert is part of <CaseLink id={alert.ticketId} />.
          </p>
        )}
      </Card>

      <div className={styles.columns}>
        {/* Left column */}
        <div className={styles.column}>
          <Card title="Details" titleId="details-title">
            <DetailList
              items={[
                { label: 'Title', value: alert.title },
                { label: 'Time', value: <span className={textStyles.mono}>{new Date(parseApiDate(alert.timestamp)).toLocaleString('en-GB')}</span> },
                { label: 'Severity', value: alert.severity },
                { label: 'Source', value: alert.source },
                { label: 'Source detail', value: <span className={textStyles.mono}>{alert.sourceDetail}</span> },
                { label: 'Status', value: statusLabels[alert.status] },
                { label: 'SLA', value: <SlaBadge sla={alert.sla} now={now} /> },
              ]}
            />
          </Card>

          <Card
            title="Observables"
            titleId="observables-title"
            badge={observables ? <Badge count>{observables.length}</Badge> : undefined}
            flush
          >
            {observablesError ? (
              <Message layout="inset">{observablesError}</Message>
            ) : observables === null ? (
              <EmptyText>Loading observables…</EmptyText>
            ) : observables.length === 0 ? (
              <EmptyText>No observables for this alert.</EmptyText>
            ) : (
              <ul className={styles.related}>
                {observables.map(item => (
                  <li key={item.id}>
                    <span>{item.type}</span>
                    <span className={styles.observableValue}>{item.value}</span>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        </div>

        {/* Right column */}
        <div className={styles.column}>
          <Card title="Properties" titleId="properties-title">
            <DetailList items={properties} />
          </Card>

          <Card
            title="Other alerts of this customer"
            titleId="related-title"
            badge={!relatedLoading && !relatedError ? <Badge count>{related.length}</Badge> : undefined}
            flush
          >
            {relatedLoading ? (
              <EmptyText>Loading alerts…</EmptyText>
            ) : relatedError ? (
              <Message layout="inset">{relatedError}</Message>
            ) : related.length === 0 ? (
              <EmptyText>No other alerts for this customer.</EmptyText>
            ) : (
              <ul className={styles.related}>
                {related.map(item => (
                  <li key={item.id}>
                    <LinkButton onClick={() => onChanged(item)}>
                      {item.title}
                    </LinkButton>
                    <span>{alertCode(item.id)} · {item.source} · {formatAge(item.timestamp, now)}</span>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        </div>
      </div>
    </>
  )
}
