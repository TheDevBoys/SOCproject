import type { Report } from '../../../../src/types/reports'
import { formatMinutes, formatNumber, formatPercentage, unavailableLabel } from '../format'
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
      detail: slaAvailable
        ? `${formatNumber(sla.metWithinTarget ?? 0)} of ${formatNumber(sla.measured)} completed cases met both targets`
        : sla.available
          ? 'no case has completed its SLA timers yet'
          : sla.unavailableReason ?? 'no SLA data',
      unavailable: !slaAvailable,
    },
  ]

  if (sla.available) {
    metrics.push(
      {
        label: 'Response SLA compliance',
        value: sla.responseCompliancePercentage === null ? unavailableLabel : formatPercentage(sla.responseCompliancePercentage),
        detail: `${formatNumber(sla.responseMeasured)} cases with a first response or a breached target`,
        unavailable: sla.responseCompliancePercentage === null,
      },
      {
        label: 'Resolution SLA compliance',
        value: sla.resolutionCompliancePercentage === null ? unavailableLabel : formatPercentage(sla.resolutionCompliancePercentage),
        detail: `${formatNumber(sla.resolutionMeasured)} cases resolved or past their target`,
        unavailable: sla.resolutionCompliancePercentage === null,
      },
      {
        label: 'Avg. first response time',
        value: formatMinutes(sla.averageFirstResponseMinutes),
        detail: 'business time, pauses excluded',
        unavailable: sla.averageFirstResponseMinutes === null,
      },
      {
        label: 'Avg. resolution time',
        value: formatMinutes(sla.averageResolutionMinutes),
        detail: 'business time, pauses excluded',
        unavailable: sla.averageResolutionMinutes === null,
      },
      {
        label: 'SLA breaches',
        value: formatNumber(sla.breached ?? 0),
        detail: `${formatNumber(sla.activeBreaches)} still open, ${formatNumber(sla.completedBreaches)} completed late`,
      },
      {
        label: 'Within SLA targets',
        value: formatNumber(sla.metWithinTarget ?? 0),
        detail: `${formatNumber(sla.pending)} cases still running, ${formatNumber(sla.casesWithoutSla)} without SLA`,
      },
    )
  }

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
