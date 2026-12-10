'use client'

import Link from 'next/link'
import { useParams } from 'next/navigation'
import { useCallback, useEffect, useState } from 'react'
import { useTopbarTitle } from '../../../../src/components/layout/PageTopbar'
import Button from '../../../../src/components/ui/Button'
import Card from '../../../../src/components/ui/Card'
import DropDown from '../../../../src/components/ui/DropDown'
import { useAuth } from '../../../../src/hooks/useAuth'
import { useNow } from '../../../../src/hooks/useNow'
import { usePermission } from '../../../../src/hooks/usePermission'
import { getAlertsForTicket } from '../../../../src/services/alerts'
import {
  assignTicket,
  escalateTicket,
  getTicket,
  getTicketHistory,
  updateTicketStatus,
} from '../../../../src/services/tickets'
import { formatShortDateTime, parseApiDate } from '../../../../src/utils/dates'
import { activeTimer, formatRemaining, liveTimer, slaStatusLabels } from '../../../../src/utils/sla'
import listStyles from '../page.module.css'
import styles from './detail.module.css'
import type { Alert } from '../../../../src/types/alert'
import type { Severity, Ticket, TicketHistoryItem, TicketStatus } from '../../../../src/types/ticket'

/* =========================
   Types
========================= */

type Tab = 'overview' | 'tasks' | 'observables' | 'alerts' | 'evidence' | 'timeline'

type Verdict = 'Malicious' | 'Suspicious' | 'Affected'

type CaseTask = {
  id: number
  title: string
  owner: string
  done: boolean
  note: string
}

type Observable = {
  type: string
  value: string
  verdict: Verdict
  context: string
}

type EvidenceFile = {
  name: string
  size: string
  uploadedBy: string
  retentionDays: number
}

type ChatMessage = {
  id: number
  author: string
  role: string
  external: boolean
  time: string
  text: string
}

/* =========================
   Sample data
   Tasks, observables, evidence and chat have no backend yet.
   Replace these with API calls once the endpoints exist.
========================= */

const tasks: CaseTask[] = [
  { id: 1, title: 'Validate alert and confirm severity', owner: 'M. Jansen (T1)', done: true, note: '09:58' },
  { id: 2, title: 'Check phishing domain and IP in threat intel', owner: 'M. Jansen (T1)', done: true, note: '10:03' },
  { id: 3, title: 'End sessions and block account', owner: 'R. Visser (T2)', done: true, note: '10:09' },
  { id: 4, title: 'Inform customer contact via case chat', owner: 'R. Visser (T2)', done: true, note: '10:11' },
  { id: 5, title: 'Request sign-in logs (last 72 hours)', owner: 'R. Visser (T2)', done: true, note: '10:14' },
  { id: 6, title: 'Check mailbox rules and forwarding settings', owner: 'R. Visser (T2)', done: false, note: 'deadline 10:45' },
  { id: 7, title: 'Reset password and re-register MFA', owner: 'Waiting on customer', done: false, note: 'after approval' },
  { id: 8, title: 'Find other recipients of the phishing email', owner: 'Unassigned', done: false, note: '' },
  { id: 9, title: 'Final report and lessons learned', owner: 'Unassigned', done: false, note: '' },
]

const observables: Observable[] = [
  { type: 'Domain', value: 'secure-login-bankalpha.example', verdict: 'Malicious', context: 'Phishing site, link in the email' },
  { type: 'Email address', value: 'hr-update@bankalpha-portal.example', verdict: 'Malicious', context: 'Sender of the phishing email' },
  { type: 'IP address', value: '203.0.113.58', verdict: 'Suspicious', context: 'Second sign-in, other country' },
  { type: 'User', value: 't.mulder@bankalpha.example', verdict: 'Affected', context: 'Account blocked 10:09' },
]

const evidence: EvidenceFile[] = [
  { name: 'signin-logs-72u.json', size: '2.1 MB', uploadedBy: 'R. Visser, 10:14', retentionDays: 90 },
  { name: 'mailbox-audit-export.csv', size: '640 kB', uploadedBy: 'R. Visser, 10:18', retentionDays: 90 },
  { name: 'phishing-mail.eml', size: '48 kB', uploadedBy: 'M. Jansen, 10:00', retentionDays: 90 },
]

const chat: ChatMessage[] = [
  { id: 1, author: 'M. Jansen', role: 'Tier 1', external: false, time: '10:06', text: 'Escalated to Tier 2: link clicked, then a sign-in from two countries and a forwarding rule to an external address.' },
  { id: 2, author: 'R. Visser', role: 'Tier 2', external: false, time: '10:09', text: 'Account blocked and sessions ended. I will inform the customer contact.' },
  { id: 3, author: 'J. Peeters', role: 'Customer contact', external: true, time: '10:13', text: 'Received. The employee is available. We can reset the password once you approve.' },
  { id: 4, author: 'R. Visser', role: 'Tier 2', external: false, time: '10:15', text: 'The sign-in logs also show SharePoint access. Checking for a possible data leak.' },
]

/* =========================
   Labels and colours
========================= */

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

const verdictBadges: Record<Verdict, string> = {
  Malicious: listStyles.critical,
  Suspicious: listStyles.medium,
  Affected: listStyles.low,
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

// The SLA timers change on the server, so reload the case every minute.
const refreshMs = 60_000

/* =========================
   Helpers
========================= */

function caseReference(id: number) {
  return `CASE-${String(id).padStart(4, '0')}`
}

function isFinished(ticket: Ticket) {
  return ticket.status === 'Resolved' || ticket.status === 'Closed'
}

// "3 Dec 2026, 10:15"
function formatFullDateTime(value: string) {
  return new Date(parseApiDate(value)).toLocaleString('en-GB', { dateStyle: 'medium', timeStyle: 'short' })
}

// Small pill that shows a block still uses sample data.
function SampleBadge() {
  return <span className={styles.sampleBadge}>Sample data</span>
}

/* =========================
   Page
========================= */

export default function CaseDetailPage() {
  // The [id] folder makes the id part of the URL: /cases/4 gives id "4".
  const params = useParams<{ id: string }>()
  const id = Number(params.id)
  const validId = Number.isInteger(id) && id > 0

  const { user } = useAuth()
  const canUpdate = usePermission('ticket.update')
  const canAssign = usePermission('ticket.assign')
  const canReadAlerts = usePermission('alert.read')
  const now = useNow()

  const [ticket, setTicket] = useState<Ticket | null>(null)
  const [history, setHistory] = useState<TicketHistoryItem[]>([])
  const [alerts, setAlerts] = useState<Alert[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [tab, setTab] = useState<Tab>('overview')

  // Shows "Cases / CASE-0004" in the top bar.
  useTopbarTitle(validId ? `Cases / ${caseReference(id)}` : null)

  // Loads the case, its history and its alerts at the same time.
  const load = useCallback(async () => {
    if (!validId) return

    try {
      const [caseData, historyData, alertData] = await Promise.all([
        getTicket(id),
        getTicketHistory(id),
        canReadAlerts ? getAlertsForTicket(id) : Promise.resolve([]),
      ])
      setTicket(caseData)
      setHistory(historyData)
      setAlerts(alertData)
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load this case.')
    } finally {
      setLoading(false)
    }
  }, [id, validId, canReadAlerts])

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

  if (!validId || !ticket) {
    return (
      <main className={listStyles.main}>
        <Link href="/cases" className={listStyles.caseLink}>← Back to cases</Link>
        {validId && loading ? (
          <p className={listStyles.muted}>Loading case…</p>
        ) : (
          <p role="alert" className={listStyles.error}>
            {validId ? error ?? 'Could not load this case.' : 'This is not a valid case number.'}
          </p>
        )}
      </main>
    )
  }

  const assignedToMe = ticket.assignedUserId !== null && ticket.assignedUserId === user?.id
  const canEscalate = canUpdate && ticket.tier < 3 && !isFinished(ticket)
  const canClose = canUpdate && ticket.nextStatuses.includes('Closed')
  const otherStatuses = ticket.nextStatuses.filter(status => status !== 'Closed')
  const doneTasks = tasks.filter(task => task.done).length

  const tabs: { id: Tab; label: string }[] = [
    { id: 'overview', label: 'Overview' },
    { id: 'tasks', label: `Tasks ${doneTasks}/${tasks.length}` },
    { id: 'observables', label: `Observables ${observables.length}` },
    { id: 'alerts', label: `Alerts ${alerts.length}` },
    { id: 'evidence', label: `Evidence ${evidence.length}` },
    { id: 'timeline', label: 'Timeline' },
  ]

  return (
    <main className={listStyles.main}>
      {/* Header: badges, title, actions and the SLA countdown */}
      <section className={styles.header}>
        <div className={styles.headerMain}>
          <div className={styles.badges}>
            <span className={[listStyles.pill, severityBadges[ticket.severity]].join(' ')}>{ticket.severity}</span>
            <span className={[listStyles.pill, statusBadges[ticket.status]].join(' ')}>{ticket.status}</span>
            <span className={listStyles.mono}>{caseReference(ticket.id)}</span>
            <span className={listStyles.muted}>{ticket.customerName}</span>
          </div>

          <h1>{ticket.title}</h1>

          <div className={styles.actions}>
            {canEscalate && (
              <Button type="button" loading={busy} onClick={() => escalate(ticket)}>
                Escalate to Tier {ticket.tier + 1}
              </Button>
            )}
            {canAssign && ticket.assignedUserId === null && !isFinished(ticket) && (
              <Button type="button" variant="secondary" loading={busy} onClick={() => pickUp(ticket)}>Assign to me</Button>
            )}
            {canAssign && assignedToMe && !isFinished(ticket) && (
              <Button type="button" variant="secondary" loading={busy} onClick={() => unassign(ticket)}>Unassign</Button>
            )}
            {canUpdate && otherStatuses.length > 0 && (
              <DropDown
                className={styles.statusSelect}
                aria-label={`Change status of ${caseReference(ticket.id)}`}
                value=""
                loading={busy}
                onChange={event => changeStatus(ticket, event.target.value as TicketStatus)}
              >
                <option value="" disabled>Change status</option>
                {otherStatuses.map(status => (
                  <option key={status} value={status}>{statusOptionLabels[status]}</option>
                ))}
              </DropDown>
            )}
            {canClose && (
              <Button type="button" variant="secondary" loading={busy} onClick={() => changeStatus(ticket, 'Closed')}>
                Close case
              </Button>
            )}
          </div>

          {/* Only show the explanation when the escalate button is there. */}
          {canEscalate && (
            <p className={styles.hint}>
              Escalating moves the case to the queue of the next tier. It is logged in the timeline.
            </p>
          )}
        </div>

        <SlaCountdown ticket={ticket} now={now} />
      </section>

      {error && <p role="alert" className={listStyles.error}>{error}</p>}

      <nav className={styles.tabs} aria-label="Case sections">
        {tabs.map(item => (
          <button
            key={item.id}
            type="button"
            className={item.id === tab ? styles.selectedTab : undefined}
            aria-pressed={item.id === tab}
            onClick={() => setTab(item.id)}
          >
            {item.label}
          </button>
        ))}
      </nav>

      {tab === 'overview' && (
        <div className={styles.layout}>
          <div className={styles.column}>
            <Card title="Summary" titleId="summary-heading">
              <p className={styles.text}>{ticket.description || 'No description.'}</p>
            </Card>
            <TasksCard />
            <ObservablesCard />
            <AlertsCard alerts={alerts} canRead={canReadAlerts} now={now} />
          </div>
          <div className={styles.column}>
            <PropertiesCard ticket={ticket} now={now} />
            <ChatCard />
            <EvidenceCard />
          </div>
        </div>
      )}

      {tab === 'tasks' && <TasksCard />}
      {tab === 'observables' && <ObservablesCard />}
      {tab === 'alerts' && <AlertsCard alerts={alerts} canRead={canReadAlerts} now={now} />}
      {tab === 'evidence' && <EvidenceCard />}
      {tab === 'timeline' && <TimelineCard history={history} />}
    </main>
  )
}

/* =========================
   Header parts
========================= */

// Big countdown with a bar: how much of the SLA time is used.
function SlaCountdown({ ticket, now }: { ticket: Ticket; now: number }) {
  if (!ticket.sla) {
    return <div className={styles.sla}><p className={styles.slaLabel}>No SLA</p></div>
  }

  const { kind, timer } = activeTimer(ticket.sla)
  const live = liveTimer(ticket.sla, timer, now)
  const finished = timer.stoppedAt !== null
  const usedPercent = Math.min(Math.max(100 - (live.remainingMinutes / timer.targetMinutes) * 100, 0), 100)

  return (
    <div className={styles.sla}>
      <p className={styles.slaLabel}>SLA: {kind.toLowerCase()} time · {slaStatusLabels[live.status]}</p>
      {finished ? (
        <p className={styles.slaTime}>Met</p>
      ) : (
        <p className={[styles.slaTime, styles[live.status]].join(' ')}>
          {formatRemaining(live.remainingMinutes, live.ticking)}
          <span>{live.remainingMinutes < 0 ? 'over' : 'remaining'}</span>
        </p>
      )}
      <div className={styles.slaBar}>
        <div className={styles[live.status]} style={{ width: `${usedPercent}%` }} />
      </div>
    </div>
  )
}

/* =========================
   Cards
========================= */

function PropertiesCard({ ticket, now }: { ticket: Ticket; now: number }) {
  return (
    <Card title="Properties" titleId="properties-heading">
      <dl className={styles.properties}>
        <dt>Customer</dt>
        <dd>{ticket.customerName}</dd>
        <dt>Owner</dt>
        <dd>{ticket.assignedUserName ? `${ticket.assignedUserName} (Tier ${ticket.tier})` : `Tier ${ticket.tier} queue`}</dd>
        <dt>Priority</dt>
        <dd>{ticket.priority}</dd>
        <dt>Created</dt>
        <dd>{formatFullDateTime(ticket.createdAt)}</dd>
        <dt>Escalated</dt>
        <dd>{ticket.escalatedByName ? `Tier ${ticket.tier}, by ${ticket.escalatedByName}` : 'No'}</dd>
        <dt>Last update</dt>
        <dd>{formatShortDateTime(ticket.lastUpdated, now)}</dd>
      </dl>
    </Card>
  )
}

function TasksCard() {
  const done = tasks.filter(task => task.done).length

  return (
    <Card
      title="Tasks"
      titleId="tasks-heading"
      subtitle="playbook: Account compromise, first response"
      badge={<><SampleBadge /><span className={styles.count}>{done} of {tasks.length}</span></>}
      flush
    >
      <div className={styles.progress}>
        <div style={{ width: `${(done / tasks.length) * 100}%` }} />
      </div>
      <ul className={styles.taskList}>
        {tasks.map(task => (
          <li key={task.id} className={task.done ? styles.taskDone : undefined}>
            <input type="checkbox" checked={task.done} readOnly aria-label={task.title} />
            <span>{task.title}</span>
            <span>{task.owner}</span>
            <span className={listStyles.mono}>{task.note}</span>
          </li>
        ))}
      </ul>
      <div className={styles.cardFooter}>
        <Button type="button" variant="secondary" disabled>Add task</Button>
      </div>
    </Card>
  )
}

function ObservablesCard() {
  return (
    <Card title="Observables" titleId="observables-heading" badge={<SampleBadge />} flush>
      <div className={styles.tableScroll}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th scope="col">Type</th>
              <th scope="col">Value</th>
              <th scope="col">Verdict</th>
              <th scope="col">In this case</th>
            </tr>
          </thead>
          <tbody>
            {observables.map(item => (
              <tr key={item.value}>
                <td>{item.type}</td>
                <td className={listStyles.mono}>{item.value}</td>
                <td><span className={[listStyles.pill, verdictBadges[item.verdict]].join(' ')}>{item.verdict}</span></td>
                <td>{item.context}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  )
}

// Real data: the alerts that are linked to this case.
function AlertsCard({ alerts, canRead, now }: { alerts: Alert[]; canRead: boolean; now: number }) {
  return (
    <Card title="Linked alerts" titleId="alerts-heading" flush>
      {!canRead ? (
        <p className={listStyles.empty}>You do not have permission to see alerts.</p>
      ) : alerts.length === 0 ? (
        <p className={listStyles.empty}>No alerts are linked to this case.</p>
      ) : (
        <ul className={styles.alertList}>
          {alerts.map(alert => (
            <li key={alert.id}>
              <span className={listStyles.mono}>ALR-{alert.id}</span>
              <div>
                <p className={styles.alertTitle}>{alert.title}</p>
                <p className={listStyles.muted}>{alert.source} · {alert.sourceDetail} · {formatShortDateTime(alert.timestamp, now)}</p>
              </div>
              <span className={[listStyles.pill, severityBadges[alert.severity]].join(' ')}>{alert.severity}</span>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}

function ChatCard() {
  return (
    <Card title="Case chat" titleId="chat-heading" subtitle="replaces email and phone" badge={<SampleBadge />} flush>
      <ul className={styles.chat}>
        {chat.map(message => (
          <li key={message.id}>
            <p>
              <strong>{message.author}</strong>{' '}
              <span className={message.external ? styles.external : styles.internal}>
                {message.role} · {message.external ? 'external' : 'internal'}
              </span>{' '}
              <span className={listStyles.muted}>{message.time}</span>
            </p>
            <p>{message.text}</p>
          </li>
        ))}
      </ul>
      <div className={styles.chatForm}>
        <textarea placeholder="Message to the team or the customer" disabled />
        <div className={styles.chatOptions}>
          <label><input type="radio" name="visibility" defaultChecked disabled /> Internal only</label>
          <label><input type="radio" name="visibility" disabled /> Visible to customer</label>
        </div>
        <Button type="button" disabled>Send</Button>
      </div>
    </Card>
  )
}

function EvidenceCard() {
  return (
    <Card title="Evidence" titleId="evidence-heading" badge={<SampleBadge />} flush>
      <ul className={styles.evidence}>
        {evidence.map(file => (
          <li key={file.name}>
            <div>
              <p className={styles.fileName}>{file.name}</p>
              <p className={listStyles.muted}>{file.size} · by {file.uploadedBy}</p>
            </div>
            <span className={styles.retention}>{file.retentionDays} days</span>
          </li>
        ))}
      </ul>
      <div className={styles.cardFooter}>
        <Button type="button" variant="secondary" disabled>Upload file</Button>
        <p className={listStyles.muted}>Downloads are logged. The retention label decides when a file is removed automatically.</p>
      </div>
    </Card>
  )
}

// Real data: everything that happened on the case, newest first.
function TimelineCard({ history }: { history: TicketHistoryItem[] }) {
  return (
    <Card title="Timeline" titleId="timeline-heading" flush>
      {history.length === 0 ? (
        <p className={listStyles.empty}>Nothing has happened on this case yet.</p>
      ) : (
        <ol className={styles.timeline}>
          {history.map(item => (
            <li key={item.id}>
              <span className={[listStyles.mono, listStyles.muted].join(' ')}>{formatFullDateTime(item.timestamp)}</span>
              <span>{item.action}</span>
              <span className={listStyles.muted}>{item.userName}</span>
            </li>
          ))}
        </ol>
      )}
    </Card>
  )
}