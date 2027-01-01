import Card from '../../../../src/components/ui/Card'
import CaseLink from '../../../../src/components/ui/CaseLink'
import EmptyText from '../../../../src/components/ui/EmptyText'
import SeverityBadge from '../../../../src/components/ui/SeverityBadge'
import Table from '../../../../src/components/ui/Table'
import { ownerLabel } from '../../../../src/utils/cases'
import { activeTimer, formatRemaining, liveTimer } from '../../../../src/utils/sla'
import styles from './CaseTable.module.css'
import type { Ticket } from '../../../../src/types/ticket'

type CaseTableProps = {
  // Open cases, most urgent SLA first. The dashboard decides which ones.
  cases: Ticket[]
  now: number
  loading: boolean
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

export default function CaseTable({ cases, now, loading }: CaseTableProps) {
  return (
    <Card
      title="Cases at SLA risk"
      titleId="cases-at-sla-risk"
      subtitle="by remaining time"
      flush
    >
      <Table label="Cases at SLA risk table" minWidth={560} className={styles.casesTable}>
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
                <CaseLink id={item.id} />
                <span className={styles.caseTitle}>{item.title}</span>
              </td>
              <td role="cell" data-label="Customer">{item.customerName}</td>
              <td role="cell" data-label="Severity">
                <SeverityBadge severity={item.severity} />
              </td>
              <td role="cell" data-label="Remaining">
                <span className={styles.remaining}>{remaining(item, now)}</span>
              </td>
              <td role="cell" data-label="Owner">{ownerLabel(item)}</td>
            </tr>
          ))}
        </tbody>
      </Table>
      {cases.length === 0 && <EmptyText>{loading ? 'Loading cases…' : 'No open cases.'}</EmptyText>}
    </Card>
  )
}
