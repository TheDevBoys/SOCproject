import Card from '../../../../src/components/ui/Card'
import EmptyText from '../../../../src/components/ui/EmptyText'
import ProgressBar from '../../../../src/components/ui/ProgressBar'
import Table from '../../../../src/components/ui/Table'
import textStyles from '../../../../src/components/ui/Text.module.css'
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
            {sla.unavailableReason ?? 'SLA statistics cannot be calculated with the current data.'}
          </p>
        </div>
      ) : customers.length === 0 ? (
        <EmptyText>No cases with SLA targets in this period.</EmptyText>
      ) : (
        <Table className={styles.reportTable}>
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
                      <ProgressBar
                        percent={customer.compliancePercentage ?? 0}
                        tone={customer.compliancePercentage !== null && customer.compliancePercentage < complianceWarningThreshold ? 'yellow' : 'green'}
                      />
                    </div>
                    <strong>{formatPercentage(customer.compliancePercentage)}</strong>
                  </div>
                </td>
                <td role="cell" data-label="Avg. resolution time">{formatMinutes(customer.averageResolutionMinutes)}</td>
              </tr>
            ))}
          </tbody>
        </Table>
      )}

      <p className={[textStyles.note, styles.footer].join(' ')}>
        Cases created in this period. Compliance counts only cases whose response and resolution timers have both finished,
        or that breached a target. Only customers you have access to.
      </p>
    </Card>
  )
}
