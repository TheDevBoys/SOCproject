'use client'

import { useEffect, useState } from 'react'
import styles from './page.module.css'
import cardStyles from '../../../src/components/ui/CardTable.module.css'
import Button from '../../../src/components/ui/Button'
import SearchField from '../../../src/components/ui/SearchField'
import DropDown from '../../../src/components/ui/DropDown'
import FilterPanel from '../../../src/components/ui/FilterPanel'
import TextField from '../../../src/components/ui/TextField'
import { auditLogExportUrl, getAuditLog, getAuditLogActors } from '../../../src/services/auditLog'
import { getCustomers } from '../../../src/services/customers'
import { parseApiDate } from '../../../src/utils/dates'
import {
  auditCategories,
  auditResults,
  type AuditCategory,
  type AuditLogActor,
  type AuditLogEntry,
  type AuditLogFilters,
  type AuditLogPage,
  type AuditResult,
} from '../../../src/types/auditLog'
import type { CustomerSummary } from '../../../src/types/customer'

const categoryLabels: Record<AuditCategory, string> = {
  Authentication: 'Sign-in and 2FA',
  UserManagement: 'User management',
  RoleManagement: 'Roles and permissions',
  CustomerAccess: 'Customer access',
  Customer: 'Customers',
  Case: 'Cases',
  Alert: 'Alerts',
  Evidence: 'Evidence',
  Report: 'Reports',
  Retention: 'Retention',
  AuditLog: 'Audit log',
}

const resultLabels: Record<AuditResult, string> = {
  Success: 'Success',
  Failure: 'Failure',
  Unknown: 'Not recorded',
}

function resultText(success: boolean | null) {
  return success === null ? 'Not recorded' : success ? 'Success' : 'Failure'
}

function targetText(entry: AuditLogEntry) {
  return entry.targetName ?? entry.targetId ?? '-'
}

const periods = [
  { hours: 24, label: 'Last 24 hours' },
  { hours: 24 * 7, label: 'Last 7 days' },
  { hours: 24 * 30, label: 'Last 30 days' },
  { hours: 0, label: 'All time' },
]

const emptyFilters: AuditLogFilters = { search: '', hours: 24 * 7, from: '', to: '', actorId: '', customerId: '', category: '', result: '', page: 1 }

// Wait this long after the last key press before searching, so not every letter is a request.
const searchDelayMs = 300

// "2026-11-12 10:45:00" in the user's own time zone.
function formatTimestamp(value: string) {
  const date = new Date(parseApiDate(value))
  const pad = (part: number) => String(part).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`
}

export default function AuditLogPage() {
  const [filters, setFilters] = useState<AuditLogFilters>(emptyFilters)
  // What is typed in the search box; copied into filters after a short pause.
  const [searchText, setSearchText] = useState('')
  const [result, setResult] = useState<AuditLogPage | null>(null)
  const [actors, setActors] = useState<AuditLogActor[]>([])
  const [customers, setCustomers] = useState<CustomerSummary[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  // Options for the user and customer filters: loaded once.
  useEffect(() => {
    Promise.all([getAuditLogActors(), getCustomers()])
      .then(([actorData, customerData]) => {
        setActors(actorData)
        setCustomers(customerData)
      })
      .catch(err => setError(err instanceof Error ? err.message : 'Could not load the filters.'))
  }, [])

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setFilters(current => (current.search === searchText ? current : { ...current, search: searchText, page: 1 }))
    }, searchDelayMs)
    return () => window.clearTimeout(timer)
  }, [searchText])

  // Reload whenever a filter or the page changes.
  useEffect(() => {
    let cancelled = false
    setLoading(true)
    getAuditLog(filters)
      .then(data => {
        // A slower, older request must not overwrite a newer result.
        if (!cancelled) {
          setResult(data)
          setError(null)
        }
      })
      .catch(err => {
        if (!cancelled) setError(err instanceof Error ? err.message : 'Could not load the audit log.')
      })
      .finally(() => {
        if (!cancelled) setLoading(false)
      })
    return () => {
      cancelled = true
    }
  }, [filters])

  // Changing a filter starts again on page 1.
  function changeFilter(change: Partial<AuditLogFilters>) {
    setFilters(current => ({ ...current, ...change, page: 1 }))
  }

  const activeFilterCount = [
    filters.hours !== emptyFilters.hours && !filters.from && !filters.to,
    filters.from,
    filters.to,
    filters.actorId,
    filters.customerId,
    filters.category,
    filters.result,
  ].filter(Boolean).length
  const entries = result?.items ?? []
  const totalCount = result?.totalCount ?? 0
  const pageSize = result?.pageSize ?? 25
  const lastPage = Math.max(Math.ceil(totalCount / pageSize), 1)
  const firstShown = totalCount === 0 ? 0 : (filters.page - 1) * pageSize + 1
  const showIp = result?.canViewIpAddresses ?? false

  return (
    <main className={styles.main}>
      <div className={styles.pageHeaderWrapper}>
        <div className={styles.pageHeader}>
          <h1>Audit log</h1>
          <p>Track user activity, access changes and case actions. Every export is recorded here too.</p>
        </div>
        {/* A normal link: the browser downloads the CSV with the session cookie. */}
        <a className={styles.exportLink} href={auditLogExportUrl(filters)} download>
          Export (CSV)
        </a>
      </div>
      <div className={styles.searchHeader}>
        <div className={styles.searchHeaderLeft}>
          <SearchField
            id="audit-log-search"
            label="Search"
            placeholder={showIp ? 'Action, object, user or IP' : 'Action, object or user'}
            value={searchText}
            onChange={event => setSearchText(event.target.value)}
          />
        </div>
        <div className={styles.searchHeaderRight}>
          <FilterPanel activeCount={activeFilterCount}>
            <DropDown id="audit-log-period" label="Period" value={filters.hours} onChange={event => changeFilter({ hours: Number(event.target.value), from: '', to: '' })}>
              {periods.map(period => <option key={period.hours} value={period.hours}>{period.label}</option>)}
            </DropDown>
            <TextField id="audit-log-from" label="From" type="date" value={filters.from} max={filters.to || undefined} onChange={event => changeFilter({ from: event.target.value, hours: 0 })} />
            <TextField id="audit-log-to" label="Until" type="date" value={filters.to} min={filters.from || undefined} onChange={event => changeFilter({ to: event.target.value, hours: 0 })} />
            <DropDown id="audit-log-user" label="User" value={filters.actorId} onChange={event => changeFilter({ actorId: event.target.value })}>
              <option value="">All users</option>
              {actors.map(actor => <option key={actor.actorId} value={actor.actorId}>{actor.actorName}</option>)}
            </DropDown>
            <DropDown id="audit-log-customer" label="Customer" value={filters.customerId} onChange={event => changeFilter({ customerId: event.target.value })}>
              <option value="">All customers</option>
              {customers.map(customer => <option key={customer.id} value={customer.id}>{customer.name}</option>)}
            </DropDown>
            <DropDown id="audit-log-actionType" label="Action Type" value={filters.category} onChange={event => changeFilter({ category: event.target.value })}>
              <option value="">All actions</option>
              {auditCategories.map(category => <option key={category} value={category}>{categoryLabels[category]}</option>)}
            </DropDown>
            <DropDown id="audit-log-result" label="Result" value={filters.result} onChange={event => changeFilter({ result: event.target.value })}>
              <option value="">All results</option>
              {auditResults.map(value => <option key={value} value={value}>{resultLabels[value]}</option>)}
            </DropDown>
          </FilterPanel>
        </div>
      </div>
      {error && <p role="alert" className={styles.error}>{error}</p>}
      <section className={styles.card} aria-labelledby="audit-log-heading">
        <h2 id="audit-log-heading" className={styles.visuallyHidden}>Audit log entries</h2>
        <div className={styles.tableWrapper}>
          <table className={`${styles.table} ${cardStyles.cards}`} role="table">
            <thead>
              <tr>
                <th scope="col">Timestamp</th>
                <th scope="col">Actor</th>
                <th scope="col">Category</th>
                <th scope="col">Action</th>
                <th scope="col">Target</th>
                <th scope="col">Customer</th>
                <th scope="col">Result</th>
                {showIp && <th scope="col">IP address</th>}
              </tr>
            </thead>
            <tbody>
              {entries.map(entry => (
                <tr role="row" key={entry.id}>
                  <td role="cell" data-label="Timestamp" className={styles.muted}>{formatTimestamp(entry.occurredAt)}</td>
                  <td role="cell" data-label="Actor" className={styles.userName}>{entry.actorName}</td>
                  <td role="cell" data-label="Category" className={styles.muted}>{categoryLabels[entry.category] ?? entry.category}</td>
                  <td role="cell" data-label="Action" title={entry.details ?? undefined}>{entry.action}</td>
                  <td role="cell" data-label="Target">{targetText(entry)}</td>
                  <td role="cell" data-label="Customer">{entry.customerName ?? '-'}</td>
                  <td role="cell" data-label="Result" className={entry.success === null ? styles.muted : undefined}>{resultText(entry.success)}</td>
                  {showIp && <td role="cell" data-label="IP address" className={styles.muted}>{entry.ipAddress ?? 'Not recorded'}</td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <div className={styles.cardFooter}>
          <p className={styles.subtitle}>
            {loading
              ? 'Loading…'
              : totalCount === 0
                ? 'No entries match these filters.'
                : `Showing ${firstShown}–${firstShown + entries.length - 1} of ${totalCount} entries`}
          </p>
          <div className={styles.pager}>
            <Button type="button" variant="secondary" disabled={filters.page <= 1 || loading} onClick={() => setFilters({ ...filters, page: filters.page - 1 })}>Previous</Button>
            <Button type="button" variant="secondary" disabled={filters.page >= lastPage || loading} onClick={() => setFilters({ ...filters, page: filters.page + 1 })}>Next</Button>
          </div>
        </div>
      </section>
    </main>
  )
}
