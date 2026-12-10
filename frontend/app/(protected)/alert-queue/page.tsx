'use client'

import { useState, useEffect } from 'react'
import { useTopbarTitle } from '../../../src/components/layout/PageTopbar'
import Button from '../../../src/components/ui/Button'
import Card from '../../../src/components/ui/Card'
import SearchField from '../../../src/components/ui/SearchField'
import DropDown from '../../../src/components/ui/DropDown'
import styles from './page.module.css'
import { getAlerts } from '../../../src/services/alerts'
import { getCustomers } from '../../../src/services/customers'
import type { Alert, AlertFilters, AlertSeverity, AlertStatus } from '../../../src/types/alert'
import type { CustomerSummary } from '../../../src/types/customer'

/* =========================
   Types
========================= */

type Verdict = 'malicious' | 'internal' | 'suspicious'

type Observable = {
  type: string
  value: string
  verdict: Verdict
  seenBefore: string
}

type AlertDetail = {
  summary: { label: string; value: string; mono?: boolean }[]
  observables: Observable[]
  slaProfile: string
  retention: string
  relatedAlerts: { title: string; meta: string }[]
  activity: { time: string; text: string }[]
  rawPayload: object
}

/* =========================
   Sample data (replace with API data later)
========================= */

const alertDetails: Record<string, AlertDetail> = {
  'Ransomware behaviour: mass file encryption': {
    summary: [
      { label: 'Title', value: 'Ransomware behaviour: mass file encryption' },
      { label: 'Time', value: '2026-10-06 09:41:12 (UTC+2)', mono: true },
      { label: 'Severity', value: 'Critical (severity_id 5)' },
      { label: 'Device', value: 'BA-WKS-0412 · 10.20.4.112', mono: true },
      { label: 'User', value: 'b.devries@bankalpha.example', mono: true },
      { label: 'Process', value: 'svchost_upd.exe (parent: winword.exe)', mono: true },
      { label: 'Detection', value: 'More than 1,800 files renamed and encrypted in 90 seconds' },
      { label: 'Source', value: 'EDR agent, product name from metadata.product.name' },
    ],
    observables: [
      {
        type: 'Hash (SHA-256)',
        value: '9f2c4b7e1a03d5c8b6e24f90a7d1c3e5b8f2a4d6c0e91735ab4cd2e8f6e41a',
        verdict: 'malicious',
        seenBefore: '2 alerts, last 14 days',
      },
      { type: 'IP address', value: '10.20.4.112', verdict: 'internal', seenBefore: '5 alerts, last 30 days' },
      { type: 'File name', value: 'svchost_upd.exe', verdict: 'suspicious', seenBefore: 'Not seen before' },
    ],
    slaProfile: 'Premium 24/7',
    retention: '30 days after closing',
    relatedAlerts: [
      { title: 'Suspicious macro run in winword.exe', meta: 'Same device, 6 minutes earlier' },
      { title: 'Unusual SMB connections from BA-WKS-0412', meta: 'Same device, 5 minutes later' },
      { title: 'Phishing email with attachment received by b.devries', meta: 'Same user, 38 minutes earlier' },
    ],
    activity: [
      { time: '10:02', text: 'M. Jansen picked up the alert (status: in triage).' },
      { time: '09:41', text: 'Alert received through the API and linked to Bank Alpha.' },
      { time: '09:41', text: 'SLA clock started: critical, 1 hour to contain.' },
    ],
    rawPayload: {
      class_uid: 2004,
      class_name: 'Detection Finding',
      time: 1791272472000,
      severity_id: 5,
      status_id: 1,
      finding_info: {
        title: 'Ransomware behaviour: mass file encryption',
      },
      device: { hostname: 'BA-WKS-0412', ip: '10.20.4.112' },
      observables: [
        { name: 'device.ip', type: 'IP Address', type_id: 2, value: '10.20.4.112' },
        { name: 'file.hashes[0].value', type: 'Hash', type_id: 8, value: '9f2c4b7e...e41a' },
      ],
    },
  },
}

const verdictLabels: Record<Verdict, string> = {
  malicious: 'Malicious',
  internal: 'Internal',
  suspicious: 'Suspicious',
}

const severityClass: Record<AlertSeverity, string> = {
  Critical: styles.critical,
  High: styles.high,
  Medium: styles.medium,
  Low: styles.low,
}

const statusClass: Record<AlertStatus, string> = {
  New: styles.new,
  'In triage': styles.triage,
  Promoted: styles.low,
  Linked: styles.low,
  FalsePositive: styles.new,
}

const statusLabels: Record<AlertStatus, string> = {
  New: 'New',
  'In triage': 'In triage',
  Promoted: 'Promoted to case',
  Linked: 'Linked to case',
  FalsePositive: 'False positive',
}

const slaHours: Record<AlertSeverity, number> = {
  Critical: 1,
  High: 4,
  Medium: 8,
  Low: 24,
}

const defaultFilters: AlertFilters = {
  customerId: 'all',
  severity: 'all',
  source: 'all',
  status: 'open',
  search: '',
  sort: 'priority',
  page: 1,
}

const alertCode = (id: number) => `ALR-${id}`

const toDate = (timestamp: string) => new Date(timestamp.endsWith('Z') ? timestamp : `${timestamp}Z`)

const minutesAgo = (timestamp: string, now: number) =>
  Math.max(0, Math.floor((now - toDate(timestamp).getTime()) / 60000))

const formatTime = (timestamp: string) =>
  toDate(timestamp).toLocaleTimeString('nl-NL', { hour: '2-digit', minute: '2-digit' })

const isOpen = (alert: Alert) => alert.status === 'New' || alert.status === 'In triage'

const slaSecondsLeft = (alert: Alert, now: number) => {
  const deadline = toDate(alert.timestamp).getTime() + slaHours[alert.severity] * 3600000
  return Math.max(0, Math.floor((deadline - now) / 1000))
}

// 4342 -> "01:12:22"
const formatSla = (seconds: number) => {
  const hours = Math.floor(seconds / 3600)
  const minutes = Math.floor((seconds % 3600) / 60)
  const rest = seconds % 60
  return [hours, minutes, rest].map(part => String(part).padStart(2, '0')).join(':')
}

// 192 -> "3 h 12 min ago"
const formatAgo = (minutes: number) => {
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60
  return hours > 0 ? `${hours} h ${rest} min ago` : `${rest} min ago`
}

/* =========================
   Page
========================= */

export default function AlertQueuePage() {
  const [openAlert, setOpenAlert] = useState<Alert | null>(null)
  const [filters, setFilters] = useState<AlertFilters>(defaultFilters)
  const [now, setNow] = useState(Date.now())

  useTopbarTitle(openAlert ? `Alert queue / ${alertCode(openAlert.id)}` : null)

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(timer)
  }, [])

  return (
    <main className={styles.main}>
      {openAlert ? (
        <AlertDetailView alert={openAlert} now={now} onBack={() => setOpenAlert(null)} />
      ) : (
        <AlertListView filters={filters} setFilters={setFilters} now={now} onOpen={setOpenAlert} />
      )}
    </main>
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
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [lastUpdate, setLastUpdate] = useState('')
  const [selected, setSelected] = useState<number[]>([])

  useEffect(() => {
    getCustomers()
      .then(setCustomers)
      .catch(() => setCustomers([]))
  }, [])

  useEffect(() => {
    const timer = setTimeout(async () => {
      try {
        const result = await getAlerts({ ...filters, search: filters.search.trim() })
        setAlerts(result.items)
        setTotalCount(result.totalCount)
        setPageSize(result.pageSize)
        setLastUpdate(new Date().toLocaleTimeString('nl-NL'))
        setSelected([])
        setError('')
      } catch {
        setError('Could not load alerts. Try again later.')
      } finally {
        setLoading(false)
      }
    }, 300)

    return () => clearTimeout(timer)
  }, [filters])

  const changeFilter = (key: Exclude<keyof AlertFilters, 'page'>, value: string) => {
    setFilters({ ...filters, [key]: value, page: 1 })
  }

  const firstShown = totalCount === 0 ? 0 : (filters.page - 1) * pageSize + 1
  const lastShown = (filters.page - 1) * pageSize + alerts.length
  const hasNextPage = filters.page * pageSize < totalCount

  const toggleSelected = (id: number) => {
    setSelected(current =>
      current.includes(id) ? current.filter(item => item !== id) : [...current, id],
    )
  }

  return (
    <>
      <div className={styles.pageHeader}>
        <div>
          <h1>Alert queue</h1>
          <p>
            {totalCount.toLocaleString('en-US')} {filters.status === 'open' ? 'open alerts' : 'alerts'}, sorted by
            priority: severity and remaining SLA time set the order, not arrival time.
          </p>
        </div>
        <span className={styles.live}>
          <span className={styles.liveDot} aria-hidden="true" />
          {lastUpdate ? `Live, last update ${lastUpdate}` : 'Loading'}
        </span>
      </div>

      <section className={styles.filters} aria-label="Filter alerts">
        <SearchField
          id="alert-search"
          label="Search"
          placeholder="IP, hash, domain or title"
          value={filters.search}
          onChange={event => changeFilter('search', event.target.value)}
          containerClassName={styles.searchFilter}
        />
        <DropDown id="alert-customer" label="Customer" value={filters.customerId} onChange={event => changeFilter('customerId', event.target.value)}>
          <option value="all">All assigned ({customers.length})</option>
          {customers.map(customer => (
            <option key={customer.id} value={customer.id}>{customer.name}</option>
          ))}
        </DropDown>
        <DropDown id="alert-severity" label="Severity" value={filters.severity} onChange={event => changeFilter('severity', event.target.value)}>
          <option value="all">All</option>
          <option value="Critical">Critical</option>
          <option value="High">High</option>
          <option value="Medium">Medium</option>
          <option value="Low">Low</option>
        </DropDown>
        <DropDown id="alert-source" label="Source" value={filters.source} onChange={event => changeFilter('source', event.target.value)}>
          <option value="all">SIEM, EDR, NDR</option>
          <option value="SIEM">SIEM</option>
          <option value="EDR">EDR</option>
          <option value="NDR">NDR</option>
        </DropDown>
        <DropDown id="alert-status" label="Status" value={filters.status} onChange={event => changeFilter('status', event.target.value)}>
          <option value="open">Open (new + in triage)</option>
          <option value="New">New</option>
          <option value="In triage">In triage</option>
          <option value="Promoted">Promoted to case</option>
          <option value="Linked">Linked to case</option>
          <option value="FalsePositive">False positive</option>
        </DropDown>
        <DropDown id="alert-sort" label="Sort" value={filters.sort} onChange={event => changeFilter('sort', event.target.value)}>
          <option value="priority">Priority</option>
          <option value="sla">SLA remaining</option>
          <option value="received">Newest first</option>
        </DropDown>
      </section>

      {selected.length > 0 && (
        <section className={styles.bulkBar} aria-label="Bulk actions">
          <strong>{selected.length} selected</strong>
          {/* TODO: connect these actions to the backend */}
          <Button className={styles.smallButton}>Promote to case</Button>
          <Button variant="secondary" className={styles.smallButton}>Assign to me</Button>
          <Button variant="secondary" className={styles.smallButton}>Close as false positive</Button>
          <span className={styles.bulkNote}>Every action is recorded per alert in the audit log.</span>
        </section>
      )}

      <section className={styles.tableCard} aria-label="Open alerts">
        <div className={styles.tableScroll} role="region" aria-label="Open alerts table" tabIndex={0}>
          <table className={`${styles.table} ${styles.queueTable}`}>
            <thead>
              <tr>
                <th scope="col"><span className={styles.visuallyHidden}>Select</span></th>
                <th scope="col">Severity · score</th>
                <th scope="col">Alert</th>
                <th scope="col">Customer</th>
                <th scope="col">Received</th>
                <th scope="col">SLA remaining</th>
                <th scope="col">Assigned</th>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {alerts.map(alert => (
                <tr key={alert.id} className={selected.includes(alert.id) ? styles.selectedRow : undefined}>
                  <td>
                    <input
                      type="checkbox"
                      className={styles.checkbox}
                      checked={selected.includes(alert.id)}
                      onChange={() => toggleSelected(alert.id)}
                      aria-label={`Select ${alert.title}`}
                    />
                  </td>
                  <td>
                    <span className={styles.severityCell}>
                      <span className={`${styles.pill} ${severityClass[alert.severity]}`}>{alert.severity}</span>
                      <span className={styles.score}>{alert.score}</span>
                    </span>
                  </td>
                  <td>
                    <button type="button" className={styles.alertLink} onClick={() => onOpen(alert)}>
                      {alert.title}
                    </button>
                    <span className={styles.subText}>{alertCode(alert.id)} · {alert.source} · {alert.sourceDetail}</span>
                  </td>
                  <td>{alert.customerName}</td>
                  <td>
                    {formatTime(alert.timestamp)}
                    <span className={styles.subText}>{formatAgo(minutesAgo(alert.timestamp, now))}</span>
                  </td>
                  <td>
                    {isOpen(alert) ? (
                      <span className={[styles.slaPill, slaSecondsLeft(alert, now) < 3600 && styles.slaUrgent].filter(Boolean).join(' ')}>
                        {formatSla(slaSecondsLeft(alert, now))}
                      </span>
                    ) : (
                      <span className={styles.unassigned}>Done</span>
                    )}
                  </td>
                  <td className={alert.assignedUserName ? undefined : styles.unassigned}>{alert.assignedUserName ?? 'Unassigned'}</td>
                  <td>
                    <span className={`${styles.pill} ${statusClass[alert.status]}`}>{statusLabels[alert.status]}</span>
                  </td>
                </tr>
              ))}
              {(loading || error || alerts.length === 0) && (
                <tr>
                  <td colSpan={8} className={styles.emptyRow}>
                    {loading ? 'Loading alerts...' : error || 'No alerts match these filters.'}
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
        <footer className={styles.tableFooter}>
          <span>
            Showing {firstShown}–{lastShown} of {totalCount.toLocaleString('en-US')} alerts
          </span>
          <div className={styles.pagination}>
            <Button
              variant="secondary"
              className={styles.smallButton}
              disabled={filters.page === 1}
              onClick={() => setFilters({ ...filters, page: filters.page - 1 })}
            >
              Previous
            </Button>
            <Button
              variant="secondary"
              className={styles.smallButton}
              disabled={!hasNextPage}
              onClick={() => setFilters({ ...filters, page: filters.page + 1 })}
            >
              Next
            </Button>
          </div>
        </footer>
      </section>

      <p className={styles.footnote}>
        SLA times are examples (Critical 1 hour, High 4 hours, Medium 8 hours, Low 24 hours) and are set per customer
        contract.
      </p>
    </>
  )
}

/* =========================
   Screen 2: alert detail
========================= */

function AlertDetailView({ alert, now, onBack }: { alert: Alert; now: number; onBack: () => void }) {
  const [copied, setCopied] = useState(false)
  const detail = alertDetails[alert.title]
  const payloadText = detail ? JSON.stringify(detail.rawPayload, null, 2) : ''

  const properties = [
    { label: 'Customer', value: alert.customerName },
    { label: 'Assigned', value: alert.assignedUserName ?? 'Unassigned' },
    { label: 'Received', value: `${formatTime(alert.timestamp)} (${formatAgo(minutesAgo(alert.timestamp, now))})` },
    { label: 'Case', value: alert.ticketId ? `Case ${alert.ticketId}` : 'Not linked to a case' },
    ...(detail
      ? [
          { label: 'SLA profile', value: detail.slaProfile },
          { label: 'Retention', value: detail.retention },
        ]
      : []),
    { label: 'Priority', value: `${alert.score} of 100` },
  ]

  const copyPayload = async () => {
    try {
      await navigator.clipboard.writeText(payloadText)
      setCopied(true)
      setTimeout(() => setCopied(false), 2000)
    } catch {
      // Clipboard can be blocked (e.g. non-HTTPS or denied permission); fail silently for now.
    }
  }

  return (
    <>
      <button type="button" className={styles.backLink} onClick={onBack}>
        ← Back to alert queue
      </button>

      {/* Alert header */}
      <section className={styles.alertHeader} aria-labelledby="alert-title">
        <div className={styles.alertHeaderTop}>
          <div className={styles.alertMeta}>
            <span className={`${styles.pill} ${severityClass[alert.severity]}`}>{alert.severity}</span>
            <span className={`${styles.pill} ${statusClass[alert.status]}`}>{statusLabels[alert.status]}</span>
            <span className={styles.mono}>{alertCode(alert.id)}</span>
            <span>{alert.customerName} · source: {alert.source} · {alert.sourceDetail}</span>
          </div>
          <div className={styles.sla}>
            <span>SLA remaining</span>
            <strong>{isOpen(alert) ? formatSla(slaSecondsLeft(alert, now)) : 'Done'}</strong>
          </div>
        </div>
        <h1 id="alert-title">{alert.title}</h1>
        {/* TODO: connect these actions to the backend */}
        <div className={styles.actions}>
          <Button>Promote to case</Button>
          <Button variant="secondary">Link to existing case</Button>
          <Button variant="secondary">Close as false positive</Button>
          <Button variant="secondary">Assign</Button>
        </div>
      </section>

      <div className={styles.columns}>
        {/* Left column */}
        <div className={styles.column}>
          {detail ? (
            <>
              <Card title="Summary" titleId="summary-title" subtitle="per OCSF, class Detection Finding (2004)">
                <dl className={styles.details}>
                  {detail.summary.map(item => (
                    <div key={item.label}>
                      <dt>{item.label}</dt>
                      <dd className={item.mono ? styles.mono : undefined}>{item.value}</dd>
                    </div>
                  ))}
                </dl>
              </Card>

              <Card
                title="Observables"
                titleId="observables-title"
                subtitle={`${detail.observables.length} taken from the payload`}
                badge={<Button variant="secondary" className={`${styles.smallButton} ${styles.headerButton}`}>Add observable</Button>}
                flush
              >
                <div className={styles.tableScroll} role="region" aria-label="Observables table" tabIndex={0}>
                  <table className={styles.table}>
                    <thead>
                      <tr>
                        <th scope="col">Type</th>
                        <th scope="col">Value</th>
                        <th scope="col">Verdict</th>
                        <th scope="col">Seen before</th>
                      </tr>
                    </thead>
                    <tbody>
                      {detail.observables.map(observable => (
                        <tr key={observable.value}>
                          <td>{observable.type}</td>
                          <td className={`${styles.mono} ${styles.breakValue}`}>{observable.value}</td>
                          <td>
                            <span className={`${styles.pill} ${styles[observable.verdict]}`}>
                              {verdictLabels[observable.verdict]}
                            </span>
                          </td>
                          <td>{observable.seenBefore}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                <p className={styles.cardNote}>
                  Seen before only counts alerts inside this customer environment; data of other customers is never visible.
                </p>
              </Card>

              <Card
                title="Raw payload"
                titleId="payload-title"
                subtitle="OCSF, JSON"
                badge={
                  <Button variant="secondary" className={`${styles.smallButton} ${styles.headerButton}`} onClick={copyPayload}>
                    {copied ? 'Copied' : 'Copy'}
                  </Button>
                }
              >
                <pre className={styles.payload}>
                  <code>{payloadText}</code>
                </pre>
              </Card>
            </>
          ) : (
            <Card title="Details" titleId="details-title">
              <p className={styles.emptyText}>
                The summary, observables and raw payload for {alertCode(alert.id)} are not in the database yet.
              </p>
            </Card>
          )}
        </div>

        {/* Right column */}
        <div className={styles.column}>
          <Card title="Properties" titleId="properties-title">
            <dl className={styles.details}>
              {properties.map(item => (
                <div key={item.label}>
                  <dt>{item.label}</dt>
                  <dd>{item.value}</dd>
                </div>
              ))}
            </dl>
          </Card>

          {detail && (
            <>
              <Card
                title="Related alerts"
                titleId="related-title"
                badge={<span className={styles.count}>{detail.relatedAlerts.length}</span>}
                flush
              >
                <ul className={styles.related}>
                  {detail.relatedAlerts.map(item => (
                    <li key={item.title}>
                      {/* TODO: open the related alert once it exists in the data */}
                      <a href="#">{item.title}</a>
                      <span>{item.meta}</span>
                    </li>
                  ))}
                </ul>
              </Card>

              <Card title="Activity" titleId="activity-title">
                <ol className={styles.activity}>
                  {detail.activity.map((item, index) => (
                    <li key={index}>
                      <time className={styles.mono}>{item.time}</time>
                      <p>{item.text}</p>
                    </li>
                  ))}
                </ol>
              </Card>
            </>
          )}
        </div>
      </div>
    </>
  )
}
