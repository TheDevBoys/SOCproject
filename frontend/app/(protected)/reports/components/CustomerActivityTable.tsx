import Card from '../../../../src/components/ui/Card'
import type { ReportCustomer, ReportCustomerCount } from '../../../../src/types/reports'
import { formatNumber } from '../format'
import styles from './ReportTable.module.css'
import cardStyles from '../../../../src/components/ui/CardTable.module.css'

type CustomerActivityTableProps = {
  customers: ReportCustomer[]
  alertsPerCustomer: ReportCustomerCount[]
  casesPerCustomer: ReportCustomerCount[]
}

export default function CustomerActivityTable({ customers, alertsPerCustomer, casesPerCustomer }: CustomerActivityTableProps) {
  const alertCounts = new Map(alertsPerCustomer.map(item => [item.customerId, item.count]))
  const caseCounts = new Map(casesPerCustomer.map(item => [item.customerId, item.count]))
  const rows = customers
    .map(customer => ({
      ...customer,
      alerts: alertCounts.get(customer.id) ?? 0,
      cases: caseCounts.get(customer.id) ?? 0,
    }))
    .sort((a, b) => b.alerts - a.alerts || b.cases - a.cases || a.name.localeCompare(b.name))

  return (
    <Card title="Activity per customer" titleId="customer-activity-table" subtitle="most alerts first" flush>
      <div className={styles.tableWrapper}>
        <table className={`${styles.table} ${cardStyles.cards}`} role="table">
          <thead>
            <tr>
              <th>Customer</th>
              <th>Alerts received</th>
              <th>Cases created</th>
            </tr>
          </thead>
          <tbody>
            {rows.map(row => (
              <tr role="row" key={row.id}>
                <td role="cell" data-label="Customer" className={styles.customerName}>{row.name}</td>
                <td role="cell" data-label="Alerts received">{formatNumber(row.alerts)}</td>
                <td role="cell" data-label="Cases created">{formatNumber(row.cases)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <p className={styles.footer}>
        Only customers you have access to. An account manager never sees figures of other customers.
      </p>
    </Card>
  )
}
