import type { AlertSla, TicketSla } from '../../types/sla'
import { parseApiDate } from '../../utils/dates'
import { activeTimer, formatRemaining, liveTimer, slaClockLabels, slaStatusLabels } from '../../utils/sla'
import styles from './SlaBadge.module.css'

type SlaBadgeProps = {
  sla: TicketSla | AlertSla | null
  now: number
}

// Shows the SLA status of a ticket with the remaining time, for example "At risk 00:03:12".
export default function SlaBadge({ sla, now }: SlaBadgeProps) {
  if (!sla) {
    return <span className={[styles.badge, styles.none].join(' ')}>No SLA</span>
  }

  const { kind, timer } = activeTimer(sla)
  const live = liveTimer(sla, timer, now)
  const finished = timer.stoppedAt !== null

  let time = ''
  if (!finished) {
    const remaining = formatRemaining(live.remainingMinutes, live.ticking)
    time = live.remainingMinutes < 0 ? `${remaining} over` : remaining
  }

  const deadline = timer.deadline
    ? new Date(parseApiDate(timer.deadline)).toLocaleString('en-GB', { dateStyle: 'medium', timeStyle: 'short' })
    : null

  const details = [
    `${kind} time, ${sla.priority} priority, ${slaClockLabels[sla.clock].toLowerCase()} clock`,
    deadline && !finished ? `Due ${deadline}` : null,
    timer.status === 'Paused' ? 'Paused while waiting on the customer' : null,
  ].filter(Boolean).join('. ')

  return (
    <span className={[styles.badge, styles[live.status]].join(' ')} title={details}>
      <span className={styles.label}>{slaStatusLabels[live.status]}</span>
      {time && <span className={styles.time}>{time}</span>}
      {!finished && sla.clock === 'BusinessHours' && <span className={styles.clock}>business hrs</span>}
      <span className={styles.srOnly}>. {details}</span>
    </span>
  )
}
