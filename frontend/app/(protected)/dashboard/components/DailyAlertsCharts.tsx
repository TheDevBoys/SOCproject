import Card from '../../../../src/components/ui/Card'
import styles from './DailyAlertsCharts.module.css'

type DailyAlertsChartProps = {
  // 24 numbers: the oldest hour first, the current hour last.
  perHour: number[]
}

export default function DailyAlertsChart({ perHour }: DailyAlertsChartProps) {
  const total = perHour.reduce((sum, value) => sum + value, 0)
  const peak = Math.max(0, ...perHour)
  const average = perHour.length === 0 ? 0 : total / perHour.length

  return (
    <Card title="Incoming Alerts, Last 24 Hours" titleId="alerts-per-day" flush>
      <div className={styles.content}>
        <div className={styles.chart}>
          <div className={styles.plot}>
            <div className={styles.bars}>
              {perHour.map((value, index) => (
                <div
                  key={index}
                  className={[
                    styles.bar,
                    index === perHour.length - 1 && styles.highlight
                  ].filter(Boolean).join(' ')}
                  // Height relative to the busiest hour. A small minimum keeps empty hours visible.
                  style={{ height: `${peak === 0 ? 2 : Math.max((value / peak) * 100, 2)}%` }}
                  title={`${perHour.length - 1 - index === 0 ? 'This hour' : `${perHour.length - 1 - index} h ago`}: ${value} alerts`}
                />
              ))}
            </div>
          </div>
        </div>

        <div className={styles.xAxis}>
          <span>-24 h</span>
          <span>-18 h</span>
          <span>-12 h</span>
          <span>-6 h</span>
          <span>now</span>
        </div>
        <p className={styles.description}>
          Peak: <strong>{peak} alerts/hour</strong> · average {average.toFixed(1)}/hour · {total} in total
        </p>
      </div>
    </Card>
  )
}
