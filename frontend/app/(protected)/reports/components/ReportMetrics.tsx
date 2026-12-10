import type { Report } from '../../../../src/types/reports'
import { formatNumber, formatPercentage, unavailableLabel } from '../format'
import styles from '../page.module.css'

type Metric = {
  label: string
  value: string
  detail: string
  unavailable?: boolean
}

export default function ReportMetrics({ report }: { report: Report }) {
  const { alerts, cases, sla } = report
  const slaAvailable = sla.available && sla.compliancePercentage !== null

  const metrics: Metric[] = [
    {
      label: 'Alerts received',
      value: formatNumber(alerts.total),
      detail: `last ${report.period} days`,
    },
    {
      label: 'Currently classified as false positive',
      value: formatPercentage(alerts.currentFalsePositivePercentage),
      detail: alerts.total === 0
        ? 'no alerts received in this period'
        : `${formatNumber(alerts.currentFalsePositives)} of ${formatNumber(alerts.total)} alerts received`,
      unavailable: alerts.currentFalsePositivePercentage === null,
    },
    {
      label: 'Cases created',
      value: formatNumber(cases.created),
      detail: `${formatNumber(cases.currentlyOpen)} currently open, ${formatNumber(cases.currentlyClosed)} closed`,
    },
    {
      label: 'SLA compliance',
      value: slaAvailable ? formatPercentage(sla.compliancePercentage) : unavailableLabel,
      detail: slaAvailable ? 'cases within their SLA targets' : 'requires SLA tracking',
      unavailable: !slaAvailable,
    },
  ]

  return (
    <dl className={styles.cardContainer}>
      {metrics.map(metric => (
        <div key={metric.label} className={styles.metric}>
          <dt>{metric.label}</dt>
          <dd>
            <strong className={metric.unavailable ? styles.unavailable : undefined}>{metric.value}</strong>
            <span>{metric.detail}</span>
          </dd>
        </div>
      ))}
    </dl>
  )
}
