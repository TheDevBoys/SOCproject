'use client'

import Link from 'next/link'
import { useCallback, useEffect, useRef, useState } from 'react'
import Button from '../../../src/components/ui/Button'
import DropDown from '../../../src/components/ui/DropDown'
import TextField from '../../../src/components/ui/TextField'
import SlaBadge from '../../../src/components/sla/SlaBadge'
import { useAuth } from '../../../src/hooks/useAuth'
import { useNow } from '../../../src/hooks/useNow'
import { usePermission } from '../../../src/hooks/usePermission'
import { assignTicket, getTickets, noTicketFilters, ticketsExportUrl, updateTicketStatus } from '../../../src/services/tickets'
import { formatShortDateTime } from '../../../src/utils/dates'
import { slaSortKey } from '../../../src/utils/sla'
import NewCaseDialog from './components/NewCaseDialog'
import styles from './page.module.css'
import cardStyles from '../../../src/components/ui/CardTable.module.css'
import type { CaseTab } from '../../../src/types/case'
import type { Severity, Ticket, TicketFilters, TicketStatus } from '../../../src/types/ticket'

const severityBadges: Record<Severity, string> = {
  Critical: styles.critical,
  High: styles.high,
  Medium: styles.medium,
  Low: styles.low,
}

const statusBadges: Record<TicketStatus, string> = {
  New: styles.new,
  Open: styles.investigating,
  'Waiting on customer': styles.waiting,
  Resolved: styles.resolved,
  Closed: styles.closed,
}

// Shorter names in the "Change status" dropdown, so it stays narrow.
// The value sent to the backend stays the full status.
const statusOptionLabels: Record<TicketStatus, string> = {
  New: 'New',
  Open: 'Open',
  'Waiting on customer': 'Waiting',
  Resolved: 'Resolved',
  Closed: 'Closed',
}

const pageSize = 8
const maxWaitingReasonLength = 500

// Business-hours SLA times come from the server, so refresh the list every minute.
const refreshMs = 60_000

// Tier 1, 2 or 3 from the role key (Tier1, Tier2, Tier3). Other roles have no tier.
function tierFromRole(role: string | undefined): number | null {
  const match = /^Tier([123])$/.exec(role ?? '')
  return match ? Number(match[1]) : null
}

function caseReference(ticket: Ticket) {
  return `CASE-${String(ticket.id).padStart(4, '0')}`
}

// Resolved and closed cases are no longer open work for the SOC.
function isFinished(ticket: Ticket) {
  return ticket.status === 'Resolved' || ticket.status === 'Closed'
}

function promptWaitingReason(ticket: Ticket): string | null {
  const basePrompt = `What are you waiting for from the customer on ${caseReference(ticket)}? The resolution time pauses until the customer responds.`
  let message = basePrompt
  let value = ''

  while (true) {
    const answer = window.prompt(message, value)
    if (answer === null) return null
    const trimmed = answer.trim()
    if (trimmed.length >= 1 && trimmed.length <= maxWaitingReasonLength) {
      return trimmed
    }
    value = answer
    message = `${basePrompt}\n\nEnter a reason of 1–500 characters.`
  }
}

export default function CasesPage() {
  const { user } = useAuth()
  const canUpdate = usePermission('ticket.update')
  const canAssign = usePermission('ticket.assign')
  const canCreate = usePermission('ticket.create')
  const now = useNow()

  const [tickets, setTickets] = useState<Ticket[]>([])
  const [filters, setFilters] = useState<TicketFilters>(noTicketFilters)
  // The customers seen in the list so far, so the options stay when a filter is active.
  const [customerNames, setCustomerNames] = useState<Record<number, string>>({})
  const [creating, setCreating] = useState(false)
  const [createdCase, setCreatedCase] = useState<Ticket | null>(null)
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)
  const [busyIds, setBusyIds] = useState<Set<number>>(() => new Set())
  const [tab, setTab] = useState<CaseTab>('open')
  const [page, setPage] = useState(0)
  const busyIdsRef = useRef<Set<number>>(new Set())
  const loadRequestRef = useRef(0)
  const mountedRef = useRef(true)

  const userTier = tierFromRole(user?.role)

  const load = useCallback(async () => {
    const requestId = ++loadRequestRef.current
    try {
      const data = await getTickets(filters)
      if (!mountedRef.current || requestId !== loadRequestRef.current) return
      setTickets(data)
      setCustomerNames(current => ({ ...current, ...Object.fromEntries(data.map(item => [item.customerId, item.customerName])) }))
      setLoadError(null)
    } catch (err) {
      if (!mountedRef.current || requestId !== loadRequestRef.current) return
      setLoadError(err instanceof Error ? err.message : 'Could not load cases.')
    } finally {
      if (mountedRef.current && requestId === loadRequestRef.current) {
        setLoading(false)
      }
    }
  }, [filters])

  useEffect(() => {
    mountedRef.current = true
    void load()
    const id = window.setInterval(() => void load(), refreshMs)
    return () => {
      mountedRef.current = false
      loadRequestRef.current += 1
      window.clearInterval(id)
    }
  }, [load])

  const tabs: { id: CaseTab; label: string }[] = [
    { id: 'mine', label: 'My cases' },
    ...(userTier === null ? [] : [{ id: 'tier' as const, label: 'My tier' }]),
    { id: 'open', label: 'All open' },
    { id: 'waiting', label: 'Waiting on customer' },
    { id: 'closed', label: 'Resolved & closed' },
  ]

  // Escalated cases without an owner wait in the queue of their tier.
  // Users without a tier (for example a Superuser) see the queues of all tiers.
  const queue = tickets.filter(item =>
    !isFinished(item) &&
    item.escalatedByName !== null &&
    item.assignedUserId === null &&
    (userTier === null || item.tier === userTier)
  )

  const tabCases = casesForTab(tab).sort((a, b) => slaSortKey(a.sla, now) - slaSortKey(b.sla, now))
  const lastPage = Math.max(Math.ceil(tabCases.length / pageSize) - 1, 0)
  const currentPage = Math.min(page, lastPage)
  const visibleCases = tabCases.slice(currentPage * pageSize, (currentPage + 1) * pageSize)
  const showActions = canUpdate || canAssign

  function casesForTab(tabId: CaseTab) {
    if (tabId === 'closed') {
      return tickets.filter(isFinished)
    }

    const openCases = tickets.filter(item => !isFinished(item))

    if (tabId === 'mine') {
      return openCases.filter(item => item.assignedUserId === user?.id)
    }
    if (tabId === 'tier') {
      return openCases.filter(item => item.tier === userTier)
    }
    if (tabId === 'waiting') {
      return openCases.filter(item => item.status === 'Waiting on customer')
    }
    return openCases
  }

  function changeFilter(changes: Partial<TicketFilters>) {
    setFilters(current => ({ ...current, ...changes }))
    setPage(0)
  }

  function showCreated(ticket: Ticket) {
    setCreating(false)
    setCreatedCase(ticket)
    selectTab('open')
    void load()
  }

  function ownerLabel(ticket: Ticket) {
    return ticket.assignedUserName ? `${ticket.assignedUserName} (T${ticket.tier})` : `Tier ${ticket.tier} queue`
  }

  function selectTab(tabId: CaseTab) {
    setTab(tabId)
    setPage(0)
  }

  // Runs an action on one case, then reloads the list so the SLA times are fresh.
  async function run(ticketId: number, action: () => Promise<unknown>) {
    if (busyIdsRef.current.has(ticketId)) return
    busyIdsRef.current.add(ticketId)
    setBusyIds(new Set(busyIdsRef.current))
    setActionError(null)
    try {
      await action()
    } catch (err) {
      if (mountedRef.current) {
        setActionError(err instanceof Error ? err.message : 'The action failed.')
      }
    } finally {
      if (mountedRef.current) {
        await load()
      }
      busyIdsRef.current.delete(ticketId)
      if (mountedRef.current) {
        setBusyIds(new Set(busyIdsRef.current))
      }
    }
  }

  // Picking up a case assigns it to you. A new case becomes Open: the analysis has started,
  // which stops the response timer.
  function pickUp(ticket: Ticket) {
    if (!user || busyIdsRef.current.has(ticket.id)) return

    void run(ticket.id, async () => {
      await assignTicket(ticket.id, user.id)
      if (ticket.status === 'New' && canUpdate) {
        await updateTicketStatus(ticket.id, 'Open')
      }
    })
  }

  function changeStatus(ticket: Ticket, status: TicketStatus) {
    if (busyIdsRef.current.has(ticket.id)) return
    let reason: string | undefined

    // The SLA requires a reason when a case waits on the customer.
    if (status === 'Waiting on customer') {
      const answer = promptWaitingReason(ticket)
      if (answer === null) return
      reason = answer
    }

    if (status === 'Closed' && !window.confirm(`Close ${caseReference(ticket)}? A closed case cannot be reopened.`)) {
      return
    }

    void run(ticket.id, () => updateTicketStatus(ticket.id, status, reason))
  }

  return (
    <main className={styles.main}>
      <div className={styles.pageHeader}>
        <div>
          <h1>Cases</h1>
          <p>
            Investigations created from alerts or registered by hand. Every case has two SLA timers: the response time
            runs until the case is opened, the resolution time until it is resolved. Waiting on the customer pauses the resolution time.
          </p>
        </div>
        <div className={styles.headerActions}>
          <a className={styles.exportLink} href={ticketsExportUrl(filters)} download>
            Export (CSV)
          </a>
          {canCreate && <Button onClick={() => setCreating(true)}>New case</Button>}
        </div>
      </div>

      {creating && <NewCaseDialog onClose={() => setCreating(false)} onCreated={showCreated} />}
      {createdCase && (
        <p role="status" className={styles.success}>
          <Link href={`/cases/${createdCase.id}`} className={styles.caseLink}>{caseReference(createdCase)}</Link>{' '}
          was created for {createdCase.customerName}.
        </p>
      )}

      <section className={styles.filters} aria-label="Filter cases">
        <DropDown id="case-customer" label="Customer" value={filters.customerId} onChange={event => changeFilter({ customerId: event.target.value })}>
          <option value="">All customers</option>
          {Object.entries(customerNames).sort(([, a], [, b]) => a.localeCompare(b)).map(([id, name]) => (
            <option key={id} value={id}>{name}</option>
          ))}
        </DropDown>
        <DropDown id="case-priority" label="Priority" value={filters.priority} onChange={event => changeFilter({ priority: event.target.value as TicketFilters['priority'] })}>
          <option value="">All priorities</option>
          <option value="Critical">Critical</option>
          <option value="High">High</option>
          <option value="Medium">Medium</option>
          <option value="Low">Low</option>
        </DropDown>
        <TextField id="case-from" label="Created from" type="date" value={filters.from} max={filters.to || undefined} onChange={event => changeFilter({ from: event.target.value })} />
        <TextField id="case-to" label="Created until" type="date" value={filters.to} min={filters.from || undefined} onChange={event => changeFilter({ to: event.target.value })} />
        <Button variant="secondary" disabled={Object.values(filters).every(value => value === '')} onClick={() => changeFilter(noTicketFilters)}>
          Clear filters
        </Button>
      </section>

      {loadError && <p role="alert" className={styles.error}>{loadError}</p>}
      {actionError && <p role="alert" className={styles.error}>{actionError}</p>}

      <section className={[styles.card, styles.queue].join(' ')} aria-labelledby="queue-heading">
        <div className={styles.cardHeader}>
          <div className={styles.cardTitle}>
            <h2 id="queue-heading">{userTier === null ? 'Escalation queue' : `Tier ${userTier} queue`}</h2>
            <span className={styles.queueCount}>{queue.length} escalated, not picked up yet</span>
          </div>
        </div>
        {queue.length === 0 ? (
          <p className={styles.empty}>{loading ? 'Loading…' : 'No escalated cases are waiting in this queue.'}</p>
        ) : (
          <ul className={styles.queueList}>
            {queue.map(item => (
              <li key={item.id} className={styles.queueItem}>
                <span className={[styles.pill, severityBadges[item.severity]].join(' ')}>{item.severity}</span>
                <div className={styles.queueText}>
                  <p>
                    <Link href={`/cases/${item.id}`} className={[styles.caseRef, styles.caseLink].join(' ')}>
                      {caseReference(item)}
                    </Link>{' '}
                    {item.title}
                  </p>
                  <p className={styles.muted}>
                    {item.customerName} · tier {item.tier} · escalated by {item.escalatedByName} · last update {formatShortDateTime(item.lastUpdated, now)}
                  </p>
                </div>
                <SlaBadge sla={item.sla} now={now} />
                {canAssign && canUpdate && item.canModify && (
                  <Button type="button" loading={busyIds.has(item.id)} onClick={() => pickUp(item)}>Pick up</Button>
                )}
              </li>
            ))}
          </ul>
        )}
      </section>

      <nav className={styles.tabs} aria-label="Case lists">
        {tabs.map(item => (
          <button
            key={item.id}
            type="button"
            className={item.id === tab ? styles.selectedTab : undefined}
            aria-pressed={item.id === tab}
            onClick={() => selectTab(item.id)}
          >
            {item.label} {item.id !== 'closed' && casesForTab(item.id).length}
          </button>
        ))}
      </nav>

      <section className={styles.card} aria-label="Cases">
        <div className={styles.tableScroll} role="region" aria-label="Cases table" tabIndex={0}>
          <table className={`${styles.table} ${cardStyles.cards}`} role="table">
            <thead>
              <tr>
                <th scope="col">Case</th>
                <th scope="col">Severity</th>
                <th scope="col">Priority</th>
                <th scope="col">Customer</th>
                <th scope="col">Status</th>
                <th scope="col">Owner</th>
                <th scope="col">SLA</th>
                <th scope="col">Alerts</th>
                <th scope="col">Last update</th>
                {showActions && <th scope="col">Actions</th>}
              </tr>
            </thead>
            <tbody>
              {visibleCases.map(item => (
                <tr role="row" key={item.id}>
                  <td role="cell" data-label="Case">
                    <Link href={`/cases/${item.id}`} className={[styles.caseRef, styles.caseLink].join(' ')}>
                      {caseReference(item)}
                    </Link>
                    <span className={styles.caseTitle}>{item.title}</span>
                  </td>
                  <td role="cell" data-label="Severity">
                    <span className={[styles.pill, severityBadges[item.severity]].join(' ')}>{item.severity}</span>
                  </td>
                  <td role="cell" data-label="Priority">
                    <span className={[styles.pill, severityBadges[item.priority]].join(' ')}>{item.priority}</span>
                  </td>
                  <td role="cell" data-label="Customer">{item.customerName}</td>
                  <td role="cell" data-label="Status">
                    <span className={[styles.pill, statusBadges[item.status]].join(' ')}>{item.status}</span>
                  </td>
                  <td role="cell" data-label="Owner">
                    {/* No owner yet: you can pick the case up right here. */}
                    <div className={styles.owner}>
                      <span>{ownerLabel(item)}</span>
                      {canAssign && canUpdate && item.canModify && item.assignedUserId === null && !isFinished(item) && (
                        <button
                          type="button"
                          className={styles.pickUp}
                          disabled={busyIds.has(item.id)}
                          onClick={() => pickUp(item)}
                        >
                          Pick up
                        </button>
                      )}
                    </div>
                  </td>
                  <td role="cell" data-label="SLA">
                    <SlaBadge sla={item.sla} now={now} />
                  </td>
                  <td role="cell" data-label="Alerts">{item.alertCount}</td>
                  <td role="cell" data-label="Last update" className={[styles.mono, styles.muted].join(' ')}>{formatShortDateTime(item.lastUpdated, now)}</td>
                  {showActions && (
                    <td role="cell" data-label="Actions">
                      <div className={styles.rowActions}>
                        {canUpdate && item.canModify && item.nextStatuses.length > 0 && (
                          <DropDown
                            aria-label={`Change status of ${caseReference(item)}`}
                            value=""
                            loading={busyIds.has(item.id)}
                            onChange={event => changeStatus(item, event.target.value as TicketStatus)}
                          >
                            <option value="" disabled>Change status</option>
                            {item.nextStatuses.map(status => (
                              <option key={status} value={status}>{statusOptionLabels[status]}</option>
                            ))}
                          </DropDown>
                        )}
                      </div>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <div className={styles.cardFooter}>
          <p>
            {loading
              ? 'Loading cases…'
              : tabCases.length === 0
                ? 'No cases in this list.'
                : `Showing ${currentPage * pageSize + 1}–${currentPage * pageSize + visibleCases.length} of ${tabCases.length} cases, most urgent SLA first`}
          </p>
          <div className={styles.actions}>
            <Button type="button" variant="secondary" disabled={currentPage === 0} onClick={() => setPage(currentPage - 1)}>Previous</Button>
            <Button type="button" variant="secondary" disabled={currentPage === lastPage} onClick={() => setPage(currentPage + 1)}>Next</Button>
          </div>
        </div>
      </section>
    </main>
  )
}
