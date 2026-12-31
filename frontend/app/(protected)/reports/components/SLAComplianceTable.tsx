import Card from '../../../../src/components/ui/Card'
import type { SlaStatistics } from '../../../../src/types/reports'
import { formatMinutes, formatNumber, formatPercentage } from '../format'
import styles from './ReportTable.module.css'
import cardStyles from '../../../../src/components/ui/CardTable.module.css'

const complianceWarningThreshold = 95

export default function SLAComplianceTable({ sla }: { sla: SlaStatistics }) {
  const customers = [...sla.perCustomer].sort((a, b) => (a.compliancePercentage ?? 101) - (b.compliancePercentage ?? 101))

  return (
    <Card
      title="SLA compliance per customer"
      titleId="sla-compliance-table"
      subtitle={sla.available ? 'lowest compliance first' : undefined}
      flush
    >
      {!sla.available ? (
        <div className={styles.unavailable}>
          <strong>SLA statistics are not available yet.</strong>
          <p>
            {sla.unavailableReason ?? 'SLA statistics cannot be calculated with the current data.'}
          </p>
        </div>
      ) : customers.length === 0 ? (
        <p className={styles.footer}>No cases with SLA targets in this period.</p>
      ) : (
        <div className={styles.tableWrapper}>
          <table className={`${styles.table} ${cardStyles.cards}`} role="table">
            <thead>
              <tr>
                <th>Customer</th>
                <th>Cases</th>
                <th>Completed</th>
                <th>Within SLA</th>
                <th>Breached</th>
                <th>Compliance</th>
                <th>Avg. resolution time</th>
              </tr>
            </thead>

            <tbody>
              {customers.map(customer => (
                <tr role="row" key={customer.customerId}>
                  <td role="cell" data-label="Customer" className={styles.customerName}>{customer.customerName}</td>
                  <td role="cell" data-label="Cases">{formatNumber(customer.cases)}</td>
                  <td role="cell" data-label="Completed">{formatNumber(customer.measured)}</td>
                  <td role="cell" data-label="Within SLA">{formatNumber(customer.metWithinTarget)}</td>
                  <td role="cell" data-label="Breached">{formatNumber(customer.breached)}</td>
                  <td role="cell" data-label="Compliance">
                    <div className={styles.compliance}>
                      <div className={styles.progress}>
                        <div
                          className={[
                            styles.progressFill,
                            customer.compliancePercentage !== null && customer.compliancePercentage < complianceWarningThreshold && styles.warning,
                          ].filter(Boolean).join(' ')}
                          style={{ width: `${customer.compliancePercentage ?? 0}%` }}
                        />
                      </div>
                      <strong>{formatPercentage(customer.compliancePercentage)}</strong>
                    </div>
                  </td>
                  <td role="cell" data-label="Avg. resolution time">{formatMinutes(customer.averageResolutionMinutes)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <p className={styles.footer}>
        Cases created in this period. Compliance counts only cases whose response and resolution timers have both finished,
        or that breached a target. Only customers you have access to.
      </p>
    </Card>
  )
}
