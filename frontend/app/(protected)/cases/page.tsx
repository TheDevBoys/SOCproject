'use client'

import { useCallback, useEffect, useRef, useState } from 'react'
import Badge from '../../../src/components/ui/Badge'
import Button from '../../../src/components/ui/Button'
import Card from '../../../src/components/ui/Card'
import CaseLink from '../../../src/components/ui/CaseLink'
import DownloadLink from '../../../src/components/ui/DownloadLink'
import DropDown from '../../../src/components/ui/DropDown'
import EmptyText from '../../../src/components/ui/EmptyText'
import FilterPanel from '../../../src/components/ui/FilterPanel'
import Message from '../../../src/components/ui/Message'
import Page, { PageHeader } from '../../../src/components/ui/Page'
import Pagination from '../../../src/components/ui/Pagination'
import SeverityBadge from '../../../src/components/ui/SeverityBadge'
import Table from '../../../src/components/ui/Table'
import Tabs from '../../../src/components/ui/Tabs'
import textStyles from '../../../src/components/ui/Text.module.css'
import TextField from '../../../src/components/ui/TextField'
import { LinkButton } from '../../../src/components/ui/TextLink'
import SlaBadge from '../../../src/components/sla/SlaBadge'
import { useAuth } from '../../../src/hooks/useAuth'
import { useNow } from '../../../src/hooks/useNow'
import { usePermission } from '../../../src/hooks/usePermission'
import { assignTicket, getTickets, noTicketFilters, ticketsExportUrl, updateTicketStatus } from '../../../src/services/tickets'
import { caseReference, confirmStatusChange, isFinished, ownerLabel, statusOptionLabels } from '../../../src/utils/cases'
import { formatShortDateTime, refreshMs } from '../../../src/utils/dates'
import { slaSortKey } from '../../../src/utils/sla'
import CaseStatusBadge from './components/CaseStatusBadge'
import NewCaseDialog from './components/NewCaseDialog'
import styles from './page.module.css'
import type { CaseTab } from '../../../src/types/case'
import type { Ticket, TicketFilters, TicketStatus } from '../../../src/types/ticket'

const pageSize = 8

// Tier 1, 2 or 3 from the role key (Tier1, Tier2, Tier3). Other roles have no tier.
function tierFromRole(role: string | undefined): number | null {
  const match = /^Tier([123])$/.exec(role ?? '')
  return match ? Number(match[1]) : null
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
    const { confirmed, reason } = confirmStatusChange(ticket.id, status)
    if (!confirmed) return

    void run(ticket.id, () => updateTicketStatus(ticket.id, status, reason))
  }

  return (
    <Page>
      <PageHeader
        title="Cases"
        description="Investigations created from alerts or registered by hand. Every case has two SLA timers: the response time runs until the case is opened, the resolution time until it is resolved. Waiting on the customer pauses the resolution time."
      >
        <DownloadLink href={ticketsExportUrl(filters)}>Export (CSV)</DownloadLink>
        {canCreate && <Button onClick={() => setCreating(true)}>New case</Button>}
      </PageHeader>

      {creating && <NewCaseDialog onClose={() => setCreating(false)} onCreated={showCreated} />}
      {createdCase && (
        <Message tone="success">
          <CaseLink id={createdCase.id} /> was created for {createdCase.customerName}.
        </Message>
      )}

      <Card label="Filter cases">
        <div className={styles.filters}>
          <FilterPanel activeCount={Object.values(filters).filter(value => value !== '').length}>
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
          </FilterPanel>
        </div>
      </Card>

      <Message>{loadError}</Message>
      <Message>{actionError}</Message>

      <Card
        title={userTier === null ? 'Escalation queue' : `Tier ${userTier} queue`}
        titleId="queue-heading"
        badge={<Badge tone="yellow">{queue.length} escalated, not picked up yet</Badge>}
        tone="yellow"
        flush
      >
        {queue.length === 0 ? (
          <EmptyText>{loading ? 'Loading…' : 'No escalated cases are waiting in this queue.'}</EmptyText>
        ) : (
          <ul className={styles.queueList}>
            {queue.map(item => (
              <li key={item.id} className={styles.queueItem}>
                <SeverityBadge severity={item.severity} />
                <div className={styles.queueText}>
                  <p>
                    <CaseLink id={item.id} />{' '}
                    {item.title}
                  </p>
                  <p className={textStyles.muted}>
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
      </Card>

      <Tabs
        label="Case lists"
        items={tabs.map(item => ({
          id: item.id,
          label: item.id === 'closed' ? item.label : `${item.label} ${casesForTab(item.id).length}`,
        }))}
        selected={tab}
        onSelect={selectTab}
      />

      <Card label="Cases" flush>
        <Table label="Cases table" className={styles.casesTable}>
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
                  <CaseLink id={item.id} />
                  <span className={styles.caseTitle}>{item.title}</span>
                </td>
                <td role="cell" data-label="Severity">
                  <SeverityBadge severity={item.severity} />
                </td>
                <td role="cell" data-label="Priority">
                  <SeverityBadge severity={item.priority} />
                </td>
                <td role="cell" data-label="Customer">{item.customerName}</td>
                <td role="cell" data-label="Status">
                  <CaseStatusBadge status={item.status} />
                </td>
                <td role="cell" data-label="Owner">
                  {/* No owner yet: you can pick the case up right here. */}
                  <div className={styles.owner}>
                    <span>{ownerLabel(item)}</span>
                    {canAssign && canUpdate && item.canModify && item.assignedUserId === null && !isFinished(item) && (
                      <LinkButton
                        disabled={busyIds.has(item.id)}
                        onClick={() => pickUp(item)}
                      >
                        Pick up
                      </LinkButton>
                    )}
                  </div>
                </td>
                <td role="cell" data-label="SLA">
                  <SlaBadge sla={item.sla} now={now} />
                </td>
                <td role="cell" data-label="Alerts">{item.alertCount}</td>
                <td role="cell" data-label="Last update" className={[textStyles.mono, textStyles.muted].join(' ')}>{formatShortDateTime(item.lastUpdated, now)}</td>
                {showActions && (
                  <td role="cell" data-label="Actions">
                    {canUpdate && item.canModify && item.nextStatuses.length > 0 && (
                      <DropDown
                        aria-label={`Change status of ${caseReference(item.id)}`}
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
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </Table>
        <Pagination
          hasPrevious={currentPage > 0}
          hasNext={currentPage < lastPage}
          onPrevious={() => setPage(currentPage - 1)}
          onNext={() => setPage(currentPage + 1)}
        >
          {loading
            ? 'Loading cases…'
            : tabCases.length === 0
              ? 'No cases in this list.'
              : `Showing ${currentPage * pageSize + 1}–${currentPage * pageSize + visibleCases.length} of ${tabCases.length} cases, most urgent SLA first`}
        </Pagination>
      </Card>
    </Page>
  )
}
