'use client'

import Link from 'next/link'
import { useParams } from 'next/navigation'
import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { useTopbarTitle } from '../../../../src/components/layout/PageTopbar'
import Button from '../../../../src/components/ui/Button'
import Card from '../../../../src/components/ui/Card'
import DropDown from '../../../../src/components/ui/DropDown'
import { useAuth } from '../../../../src/hooks/useAuth'
import { useNow } from '../../../../src/hooks/useNow'
import { usePermission } from '../../../../src/hooks/usePermission'
import { getAlertsForTicket } from '../../../../src/services/alerts'
import {
  createObservable,
  createTask,
  evidenceDownloadUrl,
  getEvidence,
  getMessages,
  getObservables,
  getTasks,
  sendMessage,
  updateTask,
  uploadEvidence,
  type NewObservable,
} from '../../../../src/services/caseWork'
import {
  assignTicket,
  getTicket,
  getTicketAssignees,
  getTicketHistory,
  incidentReportUrl,
  ticketPdfUrl,
  updateTicketStatus,
} from '../../../../src/services/tickets'
import { formatShortDateTime, parseApiDate } from '../../../../src/utils/dates'
import { activeTimer, formatRemaining, liveTimer, slaStatusLabels } from '../../../../src/utils/sla'
import EscalateCaseDialog from '../components/EscalateCaseDialog'
import HandoverCaseDialog from '../components/HandoverCaseDialog'
import IncidentReportDialog from '../components/IncidentReportDialog'
import listStyles from '../page.module.css'
import styles from './detail.module.css'
import cardStyles from '../../../../src/components/ui/CardTable.module.css'
import type { AlertPage } from '../../../../src/types/alert'
import {
  observableTypes,
  observableVerdicts,
  type CaseMessage,
  type CaseTask,
  type EvidenceFile,
  type Observable,
  type ObservableType,
  type ObservableVerdict,
} from '../../../../src/types/caseWork'
import type { Severity, Ticket, TicketAssignee, TicketHistoryItem, TicketStatus } from '../../../../src/types/ticket'

/* =========================
   Types
========================= */

type Tab = 'overview' | 'tasks' | 'observables' | 'alerts' | 'evidence' | 'timeline'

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

const verdictBadges: Record<Observable['verdict'], string> = {
  Malicious: listStyles.critical,
  Suspicious: listStyles.medium,
  Affected: listStyles.low,
  Clean: listStyles.resolved,
  Unknown: listStyles.new,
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
const maxWaitingReasonLength = 500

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

// "T2" for a tier role, "Customer" for a customer user, otherwise the role key itself.
function roleShort(roleKey: string | null) {
  if (!roleKey) return ''
  const tier = /^Tier([123])$/.exec(roleKey)
  return tier ? `T${tier[1]}` : roleKey
}

// "2.1 MB", "640 kB" or "48 B".
function formatSize(bytes: number) {
  if (bytes >= 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
  if (bytes >= 1024) return `${Math.round(bytes / 1024)} kB`
  return `${bytes} B`
}

/* =========================
   Page
========================= */

const noAlerts: AlertPage = { items: [], totalCount: 0, page: 1, pageSize: 50 }

export default function CaseDetailPage() {
  // The [id] folder makes the id part of the URL: /cases/4 gives id "4".
  const params = useParams<{ id: string }>()
  const id = Number(params.id)
  const validId = Number.isInteger(id) && id > 0
  const routeId = validId ? id : null

  const { user } = useAuth()
  const hasUpdatePermission = usePermission('ticket.update')
  const hasAssignPermission = usePermission('ticket.assign')
  const canReadAlerts = usePermission('alert.read')
  // Customer users write messages the customer can see; they cannot write internal notes.
  const isCustomer = user?.role === 'Customer'
  const now = useNow()

  const [loadedTicket, setLoadedTicket] = useState<Ticket | null>(null)
  const ticket = routeId !== null && loadedTicket?.id === routeId ? loadedTicket : null
  const canUpdate = hasUpdatePermission && ticket?.canModify === true
  const canAssign = hasAssignPermission && ticket?.canModify === true
  const [assignees, setAssignees] = useState<TicketAssignee[]>([])
  const [history, setHistory] = useState<TicketHistoryItem[]>([])
  const [alerts, setAlerts] = useState<AlertPage>(noAlerts)
  const [alertPage, setAlertPage] = useState(1)
  const [tasks, setTasks] = useState<CaseTask[]>([])
  const [observables, setObservables] = useState<Observable[]>([])
  const [messages, setMessages] = useState<CaseMessage[]>([])
  const [evidence, setEvidence] = useState<EvidenceFile[]>([])
  const [loading, setLoading] = useState(validId)
  const [displayedRouteId, setDisplayedRouteId] = useState<number | null>(routeId)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [tab, setTab] = useState<Tab>('overview')
  const [escalating, setEscalating] = useState(false)
  const [handingOver, setHandingOver] = useState(false)
  const [reporting, setReporting] = useState(false)

  const activeRouteIdRef = useRef<number | null>(routeId)
  const requestSeqRef = useRef(0)
  const actionSeqRef = useRef(0)

  // Shows "Cases / CASE-0004" in the top bar.
  useTopbarTitle(validId ? `Cases / ${caseReference(id)}` : null)

  // Loads the case, its history and its alerts at the same time.
  const load = useCallback(async (targetId: number) => {
    if (activeRouteIdRef.current !== targetId) return
    const seq = ++requestSeqRef.current

    try {
      // The case itself must load. The blocks below load separately:
      // if one of them fails, the rest of the page still works.
      const [caseData, historyData] = await Promise.all([getTicket(targetId), getTicketHistory(targetId)])
      if (activeRouteIdRef.current !== targetId || requestSeqRef.current !== seq) return

      const mayAssign = hasAssignPermission && caseData.canModify && !isFinished(caseData)
      const [alertResult, taskResult, observableResult, messageResult, evidenceResult, assigneeResult] = await Promise.allSettled([
        canReadAlerts ? getAlertsForTicket(targetId, alertPage) : Promise.resolve(noAlerts),
        getTasks(targetId),
        getObservables(targetId),
        getMessages(targetId),
        getEvidence(targetId),
        mayAssign ? getTicketAssignees(targetId) : Promise.resolve([]),
      ])
      if (activeRouteIdRef.current !== targetId || requestSeqRef.current !== seq) return

      setLoadedTicket(caseData)
      setHistory(historyData)
      if (alertResult.status === 'fulfilled') setAlerts(alertResult.value)
      if (taskResult.status === 'fulfilled') setTasks(taskResult.value)
      if (observableResult.status === 'fulfilled') setObservables(observableResult.value)
      if (messageResult.status === 'fulfilled') setMessages(messageResult.value)
      if (evidenceResult.status === 'fulfilled') setEvidence(evidenceResult.value)
      if (assigneeResult.status === 'fulfilled') setAssignees(assigneeResult.value)

      const failed = [alertResult, taskResult, observableResult, messageResult, evidenceResult, assigneeResult]
        .find(result => result.status === 'rejected')
      setLoadError(failed && failed.status === 'rejected'
        ? `Part of this case could not be loaded: ${failed.reason instanceof Error ? failed.reason.message : 'unknown error'}`
        : null)
    } catch (err) {
      if (activeRouteIdRef.current !== targetId || requestSeqRef.current !== seq) return
      setLoadError(err instanceof Error ? err.message : 'Could not load this case.')
    } finally {
      if (activeRouteIdRef.current === targetId && requestSeqRef.current === seq) {
        setLoading(false)
      }
    }
  }, [alertPage, canReadAlerts, hasAssignPermission])

  useEffect(() => {
    activeRouteIdRef.current = routeId
    requestSeqRef.current += 1
    actionSeqRef.current += 1
    setLoadedTicket(null)
    setHistory([])
    setAlerts(noAlerts)
    setAlertPage(1)
    setTasks([])
    setObservables([])
    setMessages([])
    setEvidence([])
    setAssignees([])
    setLoadError(null)
    setActionError(null)
    setBusy(false)
    setLoading(routeId !== null)
    setDisplayedRouteId(routeId)
    return () => {
      activeRouteIdRef.current = null
      requestSeqRef.current += 1
      actionSeqRef.current += 1
    }
  }, [routeId])

  useEffect(() => {
    if (routeId === null) return
    void load(routeId)
    const timer = window.setInterval(() => void load(routeId), refreshMs)
    return () => {
      window.clearInterval(timer)
      requestSeqRef.current += 1
    }
  }, [load, routeId])

  // Runs one action, then reloads so the status, SLA, history and lists are fresh.
  // Returns true when the action worked, so a form knows it can clear its fields.
  async function run(action: () => Promise<unknown>): Promise<boolean> {
    const targetId = routeId
    if (targetId === null) return false

    const actionSeq = ++actionSeqRef.current
    setBusy(true)
    setActionError(null)
    let succeeded = false
    try {
      try {
        await action()
        succeeded = true
      } catch (err) {
        if (activeRouteIdRef.current === targetId && actionSeqRef.current === actionSeq) {
          setActionError(err instanceof Error ? err.message : 'The action failed.')
        }
      }

      if (activeRouteIdRef.current === targetId) {
        await load(targetId)
      }

      return succeeded
    } finally {
      if (activeRouteIdRef.current === targetId && actionSeqRef.current === actionSeq) {
        setBusy(false)
      }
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

  // Assigning to a colleague keeps the status: the analysis starts when they begin.
  function assignTo(current: Ticket, userId: string) {
    if (userId === user?.id) {
      pickUp(current)
      return
    }
    void run(() => assignTicket(current.id, userId))
  }

  // Unassigning puts the case back in the queue of its tier.
  function unassign(current: Ticket) {
    void run(() => assignTicket(current.id, null))
  }

  // The dialog saves the escalation itself; afterwards the whole case is reloaded,
  // because the tier, owner, timeline and what you may still change have all changed.
  function escalated(current: Ticket) {
    setEscalating(false)
    setActionError(null)
    void load(current.id)
  }

  // Same for a handover: the owner, the timeline and the buttons you see have changed.
  function handedOver(current: Ticket) {
    setHandingOver(false)
    setActionError(null)
    void load(current.id)
  }

  function reported(current: Ticket) {
    setReporting(false)
    setActionError(null)
    void load(current.id)
  }

  function changeStatus(current: Ticket, status: TicketStatus) {
    let reason: string | undefined

    // The SLA requires a reason when a case waits on the customer.
    if (status === 'Waiting on customer') {
      const basePrompt =
        `What are you waiting for from the customer on ${caseReference(current.id)}? The resolution time pauses until the customer responds.`
      let promptMessage = basePrompt
      let draft = ''

      while (true) {
        const answer = window.prompt(promptMessage, draft)
        if (answer === null) return
        const trimmed = answer.trim()
        if (trimmed.length >= 1 && trimmed.length <= maxWaitingReasonLength) {
          reason = trimmed
          break
        }
        draft = answer
        promptMessage = `${basePrompt}\n\nEnter a reason of 1–500 characters.`
      }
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
        {validId && (loading || displayedRouteId !== routeId) ? (
          <p className={listStyles.muted}>Loading case…</p>
        ) : (
          <p role="alert" className={listStyles.error}>
            {validId ? loadError ?? 'Could not load this case.' : 'This is not a valid case number.'}
          </p>
        )}
      </main>
    )
  }

  const assignedToMe = ticket.assignedUserId !== null && ticket.assignedUserId === user?.id
  const canEscalate = canUpdate && ticket.tier < 3 && !isFinished(ticket)
  const canClose = canUpdate && ticket.nextStatuses.includes('Closed')
  const canReport = canUpdate && ticket.status === 'Closed' && !ticket.hasReport
  const otherStatuses = ticket.nextStatuses.filter(status => status !== 'Closed')
  const otherAssignees = assignees.filter(assignee => assignee.id !== ticket.assignedUserId)
  // Handing over is for the owner (#80): to a colleague who can take the case, not to yourself.
  const handoverColleagues = assignees.filter(assignee => assignee.id !== user?.id)
  const canHandOver = canAssign && assignedToMe && !isFinished(ticket) && handoverColleagues.length > 0
  const doneTasks = tasks.filter(task => task.isDone).length

  const tabs: { id: Tab; label: string }[] = [
    { id: 'overview', label: 'Overview' },
    { id: 'tasks', label: `Tasks ${doneTasks}/${tasks.length}` },
    { id: 'observables', label: `Observables ${observables.length}` },
    { id: 'alerts', label: `Alerts ${alerts.totalCount}` },
    { id: 'evidence', label: `Evidence ${evidence.length}` },
    { id: 'timeline', label: 'Timeline' },
  ]

  return (
    <main className={listStyles.main}>
      {!ticket.canModify && <p>You have read-only access to this case.</p>}
      {/* Header: badges, title, actions and the SLA countdown */}
      <section className={styles.header}>
        <div className={styles.headerMain}>
          <div className={styles.badges}>
            <span className={[listStyles.pill, severityBadges[ticket.severity]].join(' ')}>Severity: {ticket.severity}</span>
            <span className={[listStyles.pill, severityBadges[ticket.priority]].join(' ')}>Priority: {ticket.priority}</span>
            <span className={[listStyles.pill, statusBadges[ticket.status]].join(' ')}>{ticket.status}</span>
            <span className={listStyles.mono}>{caseReference(ticket.id)}</span>
            <span className={listStyles.muted}>{ticket.customerName}</span>
          </div>

          <h1>{ticket.title}</h1>

          <div className={styles.actions}>
            {canEscalate && (
              <Button type="button" loading={busy} onClick={() => setEscalating(true)}>
                Escalate to Tier {ticket.tier + 1}
              </Button>
            )}
            {canAssign && canUpdate && ticket.assignedUserId === null && !isFinished(ticket) && (
              <Button type="button" variant="secondary" loading={busy} onClick={() => pickUp(ticket)}>Assign to me</Button>
            )}
            {canHandOver && (
              <Button type="button" variant="secondary" loading={busy} onClick={() => setHandingOver(true)}>Hand over</Button>
            )}
            {canAssign && assignedToMe && !isFinished(ticket) && (
              <Button type="button" variant="secondary" loading={busy} onClick={() => unassign(ticket)}>Unassign</Button>
            )}
            {canAssign && !isFinished(ticket) && otherAssignees.length > 0 && (
              <DropDown
                className={styles.statusSelect}
                aria-label={`Assign ${caseReference(ticket.id)} to a colleague`}
                value=""
                loading={busy}
                onChange={event => assignTo(ticket, event.target.value)}
              >
                <option value="" disabled>Assign to…</option>
                {otherAssignees.map(assignee => (
                  <option key={assignee.id} value={assignee.id}>
                    {assignee.name} ({assignee.id === user?.id ? 'you' : roleShort(assignee.role)})
                  </option>
                ))}
              </DropDown>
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
            {canReport && (
              <Button type="button" loading={busy} onClick={() => setReporting(true)}>Create report</Button>
            )}
            {ticket.hasReport && (
              <a className={listStyles.exportLink} href={incidentReportUrl(ticket.id)} download>
                Report (PDF)
              </a>
            )}
            <a className={listStyles.exportLink} href={ticketPdfUrl(ticket.id)} download>
              Export (PDF)
            </a>
          </div>

          {/* Only show the explanation when the escalate button is there. */}
          {canEscalate && (
            <p className={styles.hint}>
              Escalating moves the case to the queue of the next tier. You give a reason, which is logged in the timeline.
            </p>
          )}
          {escalating && canEscalate && (
            <EscalateCaseDialog
              ticket={ticket}
              caseReference={caseReference(ticket.id)}
              onClose={() => setEscalating(false)}
              onEscalated={escalated}
            />
          )}
          {handingOver && canHandOver && (
            <HandoverCaseDialog
              ticketId={ticket.id}
              caseReference={caseReference(ticket.id)}
              colleagues={handoverColleagues}
              roleLabel={role => roleShort(role)}
              onClose={() => setHandingOver(false)}
              onHandedOver={handedOver}
            />
          )}
          {reporting && canReport && (
            <IncidentReportDialog
              ticket={ticket}
              caseReference={caseReference(ticket.id)}
              onClose={() => setReporting(false)}
              onCreated={reported}
            />
          )}
        </div>

        <SlaCountdown ticket={ticket} now={now} />
      </section>

      {actionError && <p role="alert" className={listStyles.error}>{actionError}</p>}
      {loadError && <p role="alert" className={listStyles.error}>{loadError}</p>}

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
            <TasksCard
              tasks={tasks}
              canEdit={canUpdate}
              busy={busy}
              now={now}
              onToggle={task => run(() => updateTask(ticket.id, task.id, !task.isDone))}
              onAdd={title => run(() => createTask(ticket.id, title))}
            />
            <ObservablesCard
              observables={observables}
              canEdit={canUpdate}
              busy={busy}
              onAdd={observable => run(() => createObservable(ticket.id, observable))}
            />
            <AlertsCard alerts={alerts} canRead={canReadAlerts} now={now} onPageChange={setAlertPage} />
          </div>
          <div className={styles.column}>
            <PropertiesCard ticket={ticket} now={now} />
            <ChatCard
              messages={messages}
              isCustomer={isCustomer}
              // A customer can always reply on their own case; staff need the same rights as for other changes.
              canWrite={isCustomer || canUpdate}
              busy={busy}
              now={now}
              onSend={(text, internal) => run(() => sendMessage(ticket.id, text, internal))}
            />
            <EvidenceCard
              files={evidence}
              ticketId={ticket.id}
              canDownload={ticket.canDownloadEvidence}
              canEdit={canUpdate}
              busy={busy}
              now={now}
              onUpload={(file, days, sensitive) => run(() => uploadEvidence(ticket.id, file, days, sensitive))}
            />
          </div>
        </div>
      )}

      {tab === 'tasks' && (
        <TasksCard
          tasks={tasks}
          canEdit={canUpdate}
          busy={busy}
          now={now}
          onToggle={task => run(() => updateTask(ticket.id, task.id, !task.isDone))}
          onAdd={title => run(() => createTask(ticket.id, title))}
        />
      )}
      {tab === 'observables' && (
        <ObservablesCard
          observables={observables}
          canEdit={canUpdate}
          busy={busy}
          onAdd={observable => run(() => createObservable(ticket.id, observable))}
        />
      )}
      {tab === 'alerts' && <AlertsCard alerts={alerts} canRead={canReadAlerts} now={now} onPageChange={setAlertPage} />}
      {tab === 'evidence' && (
        <EvidenceCard
          files={evidence}
          ticketId={ticket.id}
          canDownload={ticket.canDownloadEvidence}
          canEdit={canUpdate}
          busy={busy}
          now={now}
          onUpload={(file, days, sensitive) => run(() => uploadEvidence(ticket.id, file, days, sensitive))}
        />
      )}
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
        <p className={[styles.slaTime, styles[live.status]].join(' ')}>{slaStatusLabels[live.status]}</p>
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
        {/* The tier belongs to the case, not to the owner: a superuser can own a Tier 1 case. */}
        <dt>Owner</dt>
        <dd>{ticket.assignedUserName ?? `Tier ${ticket.tier} queue`}</dd>
        <dt>Tier</dt>
        <dd>Tier {ticket.tier}</dd>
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

type TasksCardProps = {
  tasks: CaseTask[]
  canEdit: boolean
  busy: boolean
  now: number
  onToggle: (task: CaseTask) => Promise<boolean>
  onAdd: (title: string) => Promise<boolean>
}

// The checklist of the case. Ticking a task off is saved right away and shows up in the timeline.
function TasksCard({ tasks, canEdit, busy, now, onToggle, onAdd }: TasksCardProps) {
  const [title, setTitle] = useState('')
  const done = tasks.filter(task => task.isDone).length

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (title.trim() === '') return
    // Only clear the field when saving worked, so nothing typed gets lost.
    if (await onAdd(title.trim())) setTitle('')
  }

  // Time it was done, the deadline, or nothing.
  function note(task: CaseTask) {
    if (task.isDone && task.completedAt) return formatShortDateTime(task.completedAt, now)
    if (task.dueAt) return `deadline ${formatShortDateTime(task.dueAt, now)}`
    return ''
  }

  return (
    <Card
      title="Tasks"
      titleId="tasks-heading"
      subtitle="checklist of this case"
      badge={<span className={styles.count}>{done} of {tasks.length}</span>}
      flush
    >
      <div className={styles.progress}>
        <div style={{ width: `${tasks.length === 0 ? 0 : (done / tasks.length) * 100}%` }} />
      </div>
      {tasks.length === 0 ? (
        <p className={listStyles.empty}>No tasks yet.</p>
      ) : (
        <ul className={styles.taskList}>
          {tasks.map(task => (
            <li key={task.id} className={task.isDone ? styles.taskDone : undefined}>
              <label className={styles.taskCheck}>
                <input
                  type="checkbox"
                  checked={task.isDone}
                  disabled={!canEdit || busy}
                  onChange={() => void onToggle(task)}
                  aria-label={task.isDone ? `Reopen task: ${task.title}` : `Complete task: ${task.title}`}
                />
              </label>
              <span>{task.title}</span>
              <span>
                {task.assignedUserName
                  ? `${task.assignedUserName}${task.assignedUserRole ? ` (${roleShort(task.assignedUserRole)})` : ''}`
                  : 'Unassigned'}
              </span>
              <span className={listStyles.mono}>{note(task)}</span>
            </li>
          ))}
        </ul>
      )}
      {canEdit && (
        <form className={styles.inlineForm} onSubmit={submit}>
          <input
            className={styles.input}
            placeholder="New task"
            aria-label="New task"
            maxLength={200}
            value={title}
            onChange={event => setTitle(event.target.value)}
          />
          <Button type="submit" variant="secondary" loading={busy} disabled={title.trim() === ''}>Add task</Button>
        </form>
      )}
    </Card>
  )
}

type ObservablesCardProps = {
  observables: Observable[]
  canEdit: boolean
  busy: boolean
  onAdd: (observable: NewObservable) => Promise<boolean>
}

const emptyObservable: NewObservable = { type: 'IP address', value: '', verdict: 'Suspicious', context: '' }

// Traces that belong to the case: IP addresses, domains, users, hosts.
function ObservablesCard({ observables, canEdit, busy, onAdd }: ObservablesCardProps) {
  const [form, setForm] = useState<NewObservable>(emptyObservable)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (form.value.trim() === '') return
    if (await onAdd({ ...form, value: form.value.trim(), context: form.context.trim() })) setForm(emptyObservable)
  }

  return (
    <Card
      title="Observables"
      titleId="observables-heading"
      badge={<span className={styles.count}>{observables.length}</span>}
      flush
    >
      {observables.length === 0 ? (
        <p className={listStyles.empty}>No observables yet.</p>
      ) : (
        <div className={styles.tableScroll}>
          <table className={`${styles.table} ${cardStyles.cards}`} role="table">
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
                <tr role="row" key={item.id}>
                  <td role="cell" data-label="Type">{item.type}</td>
                  <td role="cell" data-label="Value" className={listStyles.mono}>{item.value}</td>
                  <td role="cell" data-label="Verdict"><span className={[listStyles.pill, verdictBadges[item.verdict]].join(' ')}>{item.verdict}</span></td>
                  <td role="cell" data-label="In this case">{item.context}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {canEdit && (
        <form className={styles.observableForm} onSubmit={submit}>
          <select
            className={styles.input}
            aria-label="Observable type"
            value={form.type}
            onChange={event => setForm({ ...form, type: event.target.value as ObservableType })}
          >
            {observableTypes.map(type => <option key={type} value={type}>{type}</option>)}
          </select>
          <input
            className={styles.input}
            placeholder="Value, for example 203.0.113.58"
            aria-label="Observable value"
            maxLength={500}
            value={form.value}
            onChange={event => setForm({ ...form, value: event.target.value })}
          />
          <select
            className={styles.input}
            aria-label="Verdict"
            value={form.verdict}
            onChange={event => setForm({ ...form, verdict: event.target.value as ObservableVerdict })}
          >
            {observableVerdicts.map(verdict => <option key={verdict} value={verdict}>{verdict}</option>)}
          </select>
          <input
            className={styles.input}
            placeholder="What it means in this case"
            aria-label="Context"
            maxLength={300}
            value={form.context}
            onChange={event => setForm({ ...form, context: event.target.value })}
          />
          <Button type="submit" variant="secondary" loading={busy} disabled={form.value.trim() === ''}>Add</Button>
        </form>
      )}
    </Card>
  )
}

// Real data: the alerts that are linked to this case.
function AlertsCard({ alerts, canRead, now, onPageChange }: {
  alerts: AlertPage
  canRead: boolean
  now: number
  onPageChange: (page: number) => void
}) {
  const { items, page, pageSize, totalCount } = alerts
  const firstShown = (page - 1) * pageSize + 1

  return (
    <Card title="Linked alerts" titleId="alerts-heading" flush>
      {!canRead ? (
        <p className={listStyles.empty}>You do not have permission to see alerts.</p>
      ) : totalCount === 0 ? (
        <p className={listStyles.empty}>No alerts are linked to this case.</p>
      ) : (
        <>
          <ul className={styles.alertList}>
            {items.map(alert => (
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
          {totalCount > pageSize && (
            <div className={styles.alertPager}>
              <span>Showing {firstShown} to {firstShown + items.length - 1} of {totalCount} alerts</span>
              <Button type="button" variant="secondary" disabled={page === 1} onClick={() => onPageChange(page - 1)}>Previous</Button>
              <Button type="button" variant="secondary" disabled={page * pageSize >= totalCount} onClick={() => onPageChange(page + 1)}>Next</Button>
            </div>
          )}
        </>
      )}
    </Card>
  )
}

type ChatCardProps = {
  messages: CaseMessage[]
  isCustomer: boolean
  canWrite: boolean
  busy: boolean
  now: number
  onSend: (text: string, isInternal: boolean) => Promise<boolean>
}

// Messages between the SOC team and the customer, in place of email and phone.
function ChatCard({ messages, isCustomer, canWrite, busy, now, onSend }: ChatCardProps) {
  const [text, setText] = useState('')
  const [isInternal, setIsInternal] = useState(true)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (text.trim() === '') return
    // A customer always writes a message the SOC and the customer can see.
    if (await onSend(text.trim(), isCustomer ? false : isInternal)) setText('')
  }

  return (
    <Card title="Case chat" titleId="chat-heading" subtitle="replaces email and phone" flush>
      {messages.length === 0 ? (
        <p className={listStyles.empty}>No messages yet.</p>
      ) : (
        <ul className={styles.chat}>
          {messages.map(message => {
            const fromCustomer = message.userRole === 'Customer'
            return (
              <li key={message.id}>
                <p>
                  <strong>{message.userName}</strong>{' '}
                  <span className={fromCustomer || !message.isInternal ? styles.external : styles.internal}>
                    {fromCustomer ? 'Customer contact' : roleShort(message.userRole)} · {message.isInternal ? 'internal' : 'visible to customer'}
                  </span>{' '}
                  <span className={listStyles.muted}>{formatShortDateTime(message.createdAt, now)}</span>
                </p>
                <p className={styles.messageText}>{message.message}</p>
              </li>
            )
          })}
        </ul>
      )}
      {canWrite && (
        <form className={styles.chatForm} onSubmit={submit}>
          <textarea
            placeholder={isCustomer ? 'Message to the SOC team' : 'Message to the team or the customer'}
            aria-label="Message"
            maxLength={2000}
            value={text}
            onChange={event => setText(event.target.value)}
          />
          {!isCustomer && (
            <div className={styles.chatOptions}>
              <label>
                <input type="radio" name="visibility" checked={isInternal} onChange={() => setIsInternal(true)} /> Internal only
              </label>
              <label>
                <input type="radio" name="visibility" checked={!isInternal} onChange={() => setIsInternal(false)} /> Visible to customer
              </label>
            </div>
          )}
          <Button type="submit" loading={busy} disabled={text.trim() === ''}>Send</Button>
        </form>
      )}
    </Card>
  )
}

type EvidenceCardProps = {
  files: EvidenceFile[]
  ticketId: number
  canDownload: boolean
  canEdit: boolean
  busy: boolean
  now: number
  onUpload: (file: File, retentionDays: 30 | 90, isSensitive: boolean) => Promise<boolean>
}

const maxUploadBytes = 10 * 1024 * 1024

// Files that support the investigation. Every download is written to the audit log.
function EvidenceCard({ files, ticketId, canDownload, canEdit, busy, now, onUpload }: EvidenceCardProps) {
  const canDownloadSensitive = usePermission('evidence.download.sensitive')
  const [file, setFile] = useState<File | null>(null)
  const [retentionDays, setRetentionDays] = useState<30 | 90>(90)
  const [isSensitive, setIsSensitive] = useState(false)
  const [fileError, setFileError] = useState<string | null>(null)
  // A new key empties the file input after a successful upload.
  const [inputKey, setInputKey] = useState(0)

  function choose(chosen: File | null) {
    if (chosen && chosen.size === 0) {
      setFileError('The file is empty. Choose a non-empty file.')
    } else if (chosen && chosen.size > maxUploadBytes) {
      setFileError('The file is larger than 10 MB.')
    } else {
      setFileError(null)
    }
    setFile(chosen)
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!file || fileError) return
    if (await onUpload(file, retentionDays, isSensitive)) {
      setFile(null)
      setIsSensitive(false)
      setInputKey(key => key + 1)
    }
  }

  return (
    <Card title="Evidence" titleId="evidence-heading" badge={<span className={styles.count}>{files.length}</span>} flush>
      {files.length === 0 ? (
        <p className={listStyles.empty}>No files yet.</p>
      ) : (
        <ul className={styles.evidence}>
          {files.map(item => (
            <li key={item.id}>
              <div>
                {/* A normal link: the browser downloads the file with the session cookie. */}
                {canDownload && (!item.isSensitive || canDownloadSensitive) ? (
                  <a className={styles.fileName} href={evidenceDownloadUrl(ticketId, item.id)} download={item.fileName}>
                    {item.fileName}
                  </a>
                ) : <span className={styles.fileName}>{item.fileName}</span>}
                <p className={listStyles.muted}>
                  {formatSize(item.sizeBytes)} · by {item.uploadedByName}, {formatShortDateTime(item.uploadedAt, now)}
                </p>
              </div>
              <div className={styles.evidenceLabels}>
                {item.isSensitive && <span className={styles.sensitive}>Sensitive</span>}
                <span className={styles.retention}>{item.retentionDays} days</span>
              </div>
            </li>
          ))}
        </ul>
      )}
      <div className={styles.cardFooter}>
        {canEdit && (
          <form className={styles.uploadForm} onSubmit={submit}>
            <input
              key={inputKey}
              type="file"
              aria-label="Evidence file"
              onChange={event => choose(event.target.files?.[0] ?? null)}
            />
            <select
              className={styles.input}
              aria-label="Retention"
              value={retentionDays}
              onChange={event => setRetentionDays(Number(event.target.value) === 30 ? 30 : 90)}
            >
              <option value={30}>Keep 30 days</option>
              <option value={90}>Keep 90 days</option>
            </select>
            <label className={styles.sensitiveOption}>
              <input type="checkbox" checked={isSensitive} disabled={busy} onChange={event => setIsSensitive(event.target.checked)} />
              Sensitive
            </label>
            <Button type="submit" variant="secondary" loading={busy} disabled={!file || fileError !== null}>Upload file</Button>
          </form>
        )}
        {fileError && <p role="alert" className={listStyles.error}>{fileError}</p>}
        <p className={listStyles.muted}>Downloads are logged. Sensitive files can only be opened with an extra permission. The retention label decides when a file is removed automatically.</p>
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
              <div>
                <span>{item.action}</span>
                {/* Only colleagues get the notes of a handover; for customers this is null. */}
                {item.handover && (
                  <dl className={styles.handoverNotes}>
                    <dt>Explanation</dt>
                    <dd>{item.handover.explanation}</dd>
                    {item.handover.attentionPoints && (
                      <>
                        <dt>Attention points</dt>
                        <dd>{item.handover.attentionPoints}</dd>
                      </>
                    )}
                  </dl>
                )}
              </div>
              <span className={listStyles.muted}>{item.userName}</span>
            </li>
          ))}
        </ol>
      )}
    </Card>
  )
}