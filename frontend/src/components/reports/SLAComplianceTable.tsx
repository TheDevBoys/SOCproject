import Card from '../ui/Card'
import styles from './SLAComplianceTable.module.css'
import type { CustomerSlaRow } from '../../types/stats'

type SLAComplianceTableProps = {
  // Lowest compliance first (the backend sorts).
  rows: CustomerSlaRow[]
}

// "2 h 41 min" or "35 min".
function formatDuration(minutes: number) {
  const whole = Math.round(minutes)
  const hours = Math.floor(whole / 60)
  const rest = whole % 60
  return hours > 0 ? `${hours} h ${rest} min` : `${rest} min`
}

export default function SLAComplianceTable({ rows }: SLAComplianceTableProps) {
  return (
    <Card
      title="SLA compliance per customer"
      titleId="sla-compliance-table"
      subtitle="lowest compliance first"
      flush
    >
      <div className={styles.tableWrapper}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th>Customer</th>
              <th>Cases resolved</th>
              <th>Within SLA</th>
              <th>Compliance</th>
              <th>Avg. resolution time</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => (
              <tr key={row.customerId}>
                <td className={styles.customerName}>
                  {row.customerName}
                </td>
                <td>{row.casesResolved}</td>
                <td>{row.withinSla}</td>
                <td>
                  <div className={styles.compliance}>
                    <div className={styles.progress}>
                      <div
                        className={[
                          styles.progressFill,
                          row.compliancePercent < 95 && styles.warning
                        ].filter(Boolean).join(' ')}
                        style={{ width: `${row.compliancePercent}%` }}
                      />
                    </div>
                    <strong>{row.compliancePercent}%</strong>
                  </div>
                </td>
                <td>{formatDuration(row.avgResolutionMinutes)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className={styles.footer}>
        {rows.length === 0
          ? 'No cases were resolved in this period.'
          : 'Only customers you have access to. An account manager never sees figures of other customers.'}
      </p>
    </Card>
  )
}
