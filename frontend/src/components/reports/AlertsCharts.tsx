import Card from '../ui/Card'
import { parseApiDate } from '../../utils/dates'
import styles from './AlertsCharts.module.css'

type AlertsChartProps = {
  // Alerts per day, the oldest day first.
  alertsPerDay: number[]
  // First day of the period (UTC, from the backend).
  from: string
}

const dayMs = 24 * 60 * 60 * 1000

function dayLabel(start: number, index: number) {
  return new Date(start + index * dayMs).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })
}

export default function AlertsChart({ alertsPerDay, from }: AlertsChartProps) {
  const days = alertsPerDay.length
  const start = parseApiDate(from)
  const peak = Math.max(0, ...alertsPerDay)
  const peakIndex = alertsPerDay.indexOf(peak)
  const total = alertsPerDay.reduce((sum, value) => sum + value, 0)

  // Five labels spread evenly over the period, the last one on the final day.
  const labelIndexes = days <= 1 ? [0] : [0, 1, 2, 3, 4].map(step => Math.round((step * (days - 1)) / 4))

  return (
    <Card title="Alerts per day" titleId="alerts-per-day" subtitle={`last ${days} days`} flush>
      <div className={styles.content}>
        <div className={styles.chart}>
          <div className={styles.yAxis}>
            <span>{peak}</span>
            <span>{Math.round(peak / 2)}</span>
            <span>0</span>
          </div>
          <div className={styles.plot}>
            <div className={styles.gridLines}>
              <span />
              <span />
              <span />
            </div>
            <div className={styles.bars}>
              {alertsPerDay.map((value, index) => (
                <div
                  key={index}
                  className={[
                    styles.bar,
                    peak > 0 && index === peakIndex && styles.highlight
                  ].filter(Boolean).join(' ')}
                  style={{ height: `${peak === 0 ? 0 : (value / peak) * 100}%` }}
                  title={`${dayLabel(start, index)}: ${value} alerts`}
                />
              ))}
            </div>
          </div>
        </div>
        <div className={styles.xAxis}>
          {labelIndexes.map((index, position) => <span key={position}>{dayLabel(start, index)}</span>)}
        </div>
        <p className={styles.description}>
          {peak === 0
            ? 'No alerts in this period.'
            : <>Peak on {dayLabel(start, peakIndex)}: <strong>{peak} alerts</strong>; {total} alerts in total.</>}
        </p>
      </div>
    </Card>
  )
}
