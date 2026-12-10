import Card from '../../../../src/components/ui/Card'
import type { AlertStatistics, CaseStatistics } from '../../../../src/types/reports'
import { formatNumber } from '../format'
import styles from './AlertCaseSummary.module.css'

type AlertCaseSummaryProps = {
  alerts: AlertStatistics
  cases: CaseStatistics
}

export default function AlertCaseSummary({ alerts, cases }: AlertCaseSummaryProps) {
  const statistics = [
    { label: 'Alerts received', value: alerts.total },
    { label: 'Currently classified as false positive', value: alerts.currentFalsePositives },
    { label: 'Currently promoted to a case', value: alerts.currentPromotedToCase },
    { label: 'Currently linked to an existing case', value: alerts.currentLinkedToExistingCase },
    { label: 'Escalations to Tier 2', value: cases.escalationsToTier2 },
    { label: 'Escalations to Tier 3', value: cases.escalationsToTier3 },
  ]

  return (
    <Card title="From alert to case" titleId="alert-case-summary" flush>
      <div className={styles.content}>
        {statistics.map(statistic => (
          <div key={statistic.label} className={styles.row}>
            <span>{statistic.label}</span>
            <strong>{formatNumber(statistic.value)}</strong>
          </div>
        ))}

        <p className={styles.description}>
          Classifications show the current status of alerts received in this period, not when they were classified.
          Escalations count the escalation events recorded during this period.
        </p>
      </div>
    </Card>
  )
}
