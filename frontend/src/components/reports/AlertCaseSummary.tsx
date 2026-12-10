import Card from '../ui/Card'
import styles from './AlertCaseSummary.module.css'
import type { Report } from '../../types/stats'

type AlertCaseSummaryProps = {
  report: Report
}

const formatNumber = (value: number) => value.toLocaleString('en-US')

export default function AlertCaseSummary({ report }: AlertCaseSummaryProps) {
  const statistics = [
    { label: 'Alerts received', value: report.alertsReceived },
    { label: 'Closed as false positive', value: report.alertsFalsePositive },
    { label: 'Cases created', value: report.casesCreated },
    { label: 'Escalated to Tier 2', value: report.escalatedToTier2 },
    { label: 'Escalated to Tier 3', value: report.escalatedToTier3 },
  ]

  return (
    <Card title="From alert to case" titleId="alert-case-summary" flush>
      <div className={styles.content}>
        {statistics.map((statistic) => (
          <div key={statistic.label} className={styles.row}>
            <span>{statistic.label}</span>
            <strong>{formatNumber(statistic.value)}</strong>
          </div>
        ))}
        <p className={styles.description}>
          Counted over the selected period and the customers in the filter.
        </p>
      </div>
    </Card>
  )
}
