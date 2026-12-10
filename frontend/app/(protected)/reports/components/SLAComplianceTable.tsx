import Card from '../../../../src/components/ui/Card'
import type { SlaStatistics } from '../../../../src/types/reports'
import { formatMinutes, formatNumber, formatPercentage } from '../format'
import styles from './ReportTable.module.css'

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
            {sla.unavailableReason ?? 'SLA statistics cannot be calculated with the current data.'} SLA compliance,
            average first response time, average resolution time and breached SLAs will appear here once SLA tracking is integrated.
          </p>
        </div>
      ) : customers.length === 0 ? (
        <p className={styles.footer}>No cases with SLA targets in this period.</p>
      ) : (
        <div className={styles.tableWrapper}>
          <table className={styles.table}>
            <thead>
              <tr>
                <th>Customer</th>
                <th>Cases</th>
                <th>Within SLA</th>
                <th>Compliance</th>
                <th>Avg. resolution time</th>
              </tr>
            </thead>

            <tbody>
              {customers.map(customer => (
                <tr key={customer.customerId}>
                  <td className={styles.customerName}>{customer.customerName}</td>
                  <td>{formatNumber(customer.cases)}</td>
                  <td>{formatNumber(customer.metWithinTarget)}</td>
                  <td>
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
                  <td>{formatMinutes(customer.averageResolutionMinutes)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <p className={styles.footer}>
        Only customers you have access to. An account manager never sees figures of other customers.
      </p>
    </Card>
  )
}
