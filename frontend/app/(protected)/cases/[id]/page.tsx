'use client'

import Link from 'next/link'
import { useParams } from 'next/navigation'
import { useCallback, useEffect, useState } from 'react'
import { useTopbarTitle } from '../../../../src/components/layout/PageTopbar'
import SlaBadge from '../../../../src/components/sla/SlaBadge'
import Button from '../../../../src/components/ui/Button'
import DropDown from '../../../../src/components/ui/DropDown'
import { useAuth } from '../../../../src/hooks/useAuth'
import { useNow } from '../../../../src/hooks/useNow'
import { usePermission } from '../../../../src/hooks/usePermission'
import {
  assignTicket,
  escalateTicket,
  getTicket,
  getTicketHistory,
  updateTicketStatus,
} from '../../../../src/services/tickets'
import { formatShortDateTime, parseApiDate } from '../../../../src/utils/dates'
import listStyles from '../page.module.css'
import styles from './detail.module.css'
import type { Severity, Ticket, TicketHistoryItem, TicketStatus } from '../../../../src/types/ticket'

// The same colours as in the case list, so a case looks the same on both pages.
const severityBadges: Record<Severity, string> = {
  Critical: listStyles.critical,
  High: listStyles.high,
  Medium: listStyles.medium,
  Low: listStyles.low,
}

const statusBadges: Record<TicketStatus, string> = {
  New: listStyles.new,
  Open: listStyles.investigating,
  'Waiting on customer': listStyles.waiting,
  Resolved: listStyles.resolved,
  Closed: listStyles.closed,
}

// The SLA timers change on the server, so reload the case every minute.
const refreshMs = 60_000

function caseReference(id: number) {
  return `CASE-${String(id).padStart(4, '0')}`
}

function isFinished(ticket: Ticket) {
  return ticket.status === 'Resolved' || ticket.status === 'Closed'
}

// Full date and time for the history, for example "3 Dec 2026, 10:15".
function formatFullDateTime(value: string) {
  return new Date(parseApiDate(value)).toLocaleString('en-GB', { dateStyle: 'medium', timeStyle: 'short' })
}

export default function CaseDetailPage() {
  // The [id] folder makes the id part of the URL: /cases/4 gives id "4".
  const params = useParams<{ id: string }>()
  const id = Number(params.id)
  const validId = Number.isInteger(id) && id > 0

  const { user } = useAuth()
  const canUpdate = usePermission('ticket.update')
  const canAssign = usePermission('ticket.assign')
  const now = useNow()

  const [ticket, setTicket] = useState<Ticket | null>(null)
  const [history, setHistory] = useState<TicketHistoryItem[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  // Shows "Cases / CASE-0004" in the top bar.
  useTopbarTitle(validId ? `Cases / ${caseReference(id)}` : null)

  // Loads the case and its history at the same time.
  const load = useCallback(async () => {
    if (!validId) return

    try {
      const [caseData, historyData] = await Promise.all([getTicket(id), getTicketHistory(id)])
      setTicket(caseData)
      setHistory(historyData)
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load this case.')
    } finally {
      setLoading(false)
    }
  }, [id, validId])

  useEffect(() => {
    void load()
    const timer = window.setInterval(() => void load(), refreshMs)
    return () => window.clearInterval(timer)
  }, [load])

  // Runs one action, then reloads so the status, SLA and history are fresh.
  async function run(action: () => Promise<unknown>) {
    setBusy(true)
    setError(null)
    try {
      await action()
      await load()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'The action failed.')
    } finally {
      setBusy(false)
    }
  }

  // Picking up assigns the case to you. A new case becomes Open, which stops the response timer.
  function pickUp(current: Ticket) {
    if (!user) return

    void run(async () => {
      await assignTicket(current.id, user.id)
      if (current.status === 'New' && canUpdate) {
        await updateTicketStatus(current.id, 'Open')
      }
    })
  }

  // Unassigning puts the case back in the queue of its tier.
  function unassign(current: Ticket) {
    void run(() => assignTicket(current.id, null))
  }

  function escalate(current: Ticket) {
    if (!window.confirm(`Escalate ${caseReference(current.id)} to tier ${current.tier + 1}?`)) return
    void run(() => escalateTicket(current.id))
  }

  function changeStatus(current: Ticket, status: TicketStatus) {
    let reason: string | undefined

    // The SLA requires a reason when a case waits on the customer.
    if (status === 'Waiting on customer') {
      const answer = window.prompt(
        `What are you waiting for from the customer on ${caseReference(current.id)}? The resolution time pauses until the customer responds.`
      )
      if (answer === null) return
      if (answer.trim() === '') {
        setError('Enter a reason to set a case to Waiting on customer.')
        return
      }
      reason = answer.trim()
    }

    if (status === 'Closed' && !window.confirm(`Close ${caseReference(current.id)}? A closed case cannot be reopened.`)) {
      return
    }

    void run(() => updateTicketStatus(current.id, status, reason))
  }

  if (!validId) {
    return (
      <main className={listStyles.main}>
        <BackLink />
        <p role="alert" className={listStyles.error}>This is not a valid case number.</p>
      </main>
    )
  }

  if (!ticket) {
    return (
      <main className={listStyles.main}>
        <BackLink />
        {loading ? (
          <p className={listStyles.muted}>Loading case…</p>
        ) : (
          <p role="alert" className={listStyles.error}>{error ?? 'Could not load this case.'}</p>
        )}
      </main>
    )
  }

  const assignedToMe = ticket.assignedUserId !== null && ticket.assignedUserId === user?.id
  const canEscalate = canUpdate && ticket.tier < 3 && !isFinished(ticket)

  return (
    <main className={listStyles.main}>
      <BackLink />

      <div className={styles.header}>
        <div>
          <p className={styles.reference}>{caseReference(ticket.id)}</p>
          <h1>{ticket.title}</h1>
          <div className={styles.badges}>
            <span className={[listStyles.pill, statusBadges[ticket.status]].join(' ')}>{ticket.status}</span>
            <span className={[listStyles.pill, severityBadges[ticket.severity]].join(' ')}>Severity {ticket.severity}</span>
            <span className={[listStyles.pill, severityBadges[ticket.priority]].join(' ')}>Priority {ticket.priority}</span>
            <SlaBadge sla={ticket.sla} now={now} />
          </div>
        </div>

        <div className={styles.headerActions}>
          {canAssign && ticket.assignedUserId === null && !isFinished(ticket) && (
            <Button type="button" loading={busy} onClick={() => pickUp(ticket)}>Pick up</Button>
          )}
          {canAssign && assignedToMe && !isFinished(ticket) && (
            <Button type="button" variant="secondary" loading={busy} onClick={() => unassign(ticket)}>Unassign</Button>
          )}
          {canEscalate && (
            <Button type="button" variant="secondary" loading={busy} onClick={() => escalate(ticket)}>
              Escalate to tier {ticket.tier + 1}
            </Button>
          )}
          {canUpdate && ticket.nextStatuses.length > 0 && (
            <DropDown
              aria-label={`Change status of ${caseReference(ticket.id)}`}
              value=""
              loading={busy}
              onChange={event => changeStatus(ticket, event.target.value as TicketStatus)}
            >
              <option value="" disabled>Change status</option>
              {ticket.nextStatuses.map(status => (
                <option key={status} value={status}>{status}</option>
              ))}
            </DropDown>
          )}
        </div>
      </div>

      {error && <p role="alert" className={listStyles.error}>{error}</p>}

      <div className={styles.layout}>
        <section className={listStyles.card} aria-labelledby="description-heading">
          <div className={listStyles.cardHeader}>
            <div className={listStyles.cardTitle}>
              <h2 id="description-heading">Description</h2>
            </div>
          </div>
          <p className={styles.description}>{ticket.description || 'No description.'}</p>
        </section>

        <section className={listStyles.card} aria-labelledby="details-heading">
          <div className={listStyles.cardHeader}>
            <div className={listStyles.cardTitle}>
              <h2 id="details-heading">Details</h2>
            </div>
          </div>
          <dl className={styles.details}>
            <dt>Customer</dt>
            <dd>{ticket.customerName}</dd>
            <dt>Owner</dt>
            <dd>{ticket.assignedUserName ?? `Tier ${ticket.tier} queue`}</dd>
            <dt>Tier</dt>
            <dd>
              {ticket.tier}
              {ticket.escalatedByName && <span className={listStyles.muted}> · escalated by {ticket.escalatedByName}</span>}
            </dd>
            <dt>Alerts</dt>
            <dd>{ticket.alertCount}</dd>
            <dt>Created</dt>
            <dd className={listStyles.mono}>{formatFullDateTime(ticket.createdAt)}</dd>
            <dt>Last update</dt>
            <dd className={listStyles.mono}>{formatShortDateTime(ticket.lastUpdated, now)}</dd>
          </dl>
        </section>
      </div>

      <section className={listStyles.card} aria-labelledby="history-heading">
        <div className={listStyles.cardHeader}>
          <div className={listStyles.cardTitle}>
            <h2 id="history-heading">History</h2>
          </div>
        </div>
        {history.length === 0 ? (
          <p className={listStyles.empty}>Nothing has happened on this case yet.</p>
        ) : (
          <ol className={styles.history}>
            {history.map(item => (
              <li key={item.id}>
                <span className={[listStyles.mono, listStyles.muted].join(' ')}>{formatFullDateTime(item.timestamp)}</span>
                <span>{item.action}</span>
                <span className={listStyles.muted}>{item.userName}</span>
              </li>
            ))}
          </ol>
        )}
      </section>
    </main>
  )
}

function BackLink() {
  return (
    <Link href="/cases" className={[listStyles.caseLink, styles.back].join(' ')}>
      ← Back to cases
    </Link>
  )
}
