import Link from 'next/link'
import Card from '../../../../src/components/ui/Card'
import { activeTimer, formatRemaining, liveTimer } from '../../../../src/utils/sla'
import styles from './CaseTable.module.css'
import cardStyles from '../../../../src/components/ui/CardTable.module.css'
import type { Ticket } from '../../../../src/types/ticket'

type CaseTableProps = {
  // Open cases, most urgent SLA first. The dashboard decides which ones.
  cases: Ticket[]
  now: number
  loading: boolean
}

function caseReference(id: number) {
  return `CASE-${String(id).padStart(4, '0')}`
}

// "00:31:07" for a running timer, "Paused" or "No SLA".
function remaining(ticket: Ticket, now: number) {
  if (!ticket.sla) return 'No SLA'
  const { timer } = activeTimer(ticket.sla)
  if (timer.status === 'Paused') return 'Paused'
  const live = liveTimer(ticket.sla, timer, now)
  const text = formatRemaining(live.remainingMinutes, live.ticking)
  return live.remainingMinutes < 0 ? `${text} over` : text
}

function ownerLabel(ticket: Ticket) {
  return ticket.assignedUserName ? `${ticket.assignedUserName} (T${ticket.tier})` : `Tier ${ticket.tier} queue`
}

export default function CaseTable({ cases, now, loading }: CaseTableProps) {
  return (
    <Card
      title="Cases at SLA risk"
      titleId="cases-at-sla-risk"
      subtitle="by remaining time"
      flush
    >
      <div className={styles.tableScroll} role="region" aria-label="Cases at SLA risk table" tabIndex={0}>
        <table className={`${styles.table} ${cardStyles.cards}`} role="table">
          <thead>
            <tr>
              <th scope="col">Case</th>
              <th scope="col">Customer</th>
              <th scope="col">Severity</th>
              <th scope="col">Remaining</th>
              <th scope="col">Owner</th>
            </tr>
          </thead>
          <tbody>
            {cases.map(item => (
              <tr role="row" key={item.id}>
                <td role="cell" data-label="Case">
                  <Link href={`/cases/${item.id}`} className={styles.caseLink}>{caseReference(item.id)}</Link>
                  <span className={styles.caseTitle}>{item.title}</span>
                </td>
                <td role="cell" data-label="Customer">{item.customerName}</td>
                <td role="cell" data-label="Severity">
                  <span className={[styles.pill, item.severity === 'Critical' ? styles.critical : styles.high].join(' ')}>
                    {item.severity}
                  </span>
                </td>
                <td role="cell" data-label="Remaining">
                  <span className={styles.remaining}>{remaining(item, now)}</span>
                </td>
                <td role="cell" data-label="Owner">{ownerLabel(item)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {cases.length === 0 && <p className={styles.empty}>{loading ? 'Loading cases…' : 'No open cases.'}</p>}
      </div>
    </Card>
  )
}
