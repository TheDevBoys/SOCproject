import Card from '../../../../src/components/ui/Card'
import textStyles from '../../../../src/components/ui/Text.module.css'
import type { ReportDailyCount, ReportPeriod } from '../../../../src/types/reports'
import { formatCompact, formatDay, formatNumber } from '../format'
import styles from './AlertsChart.module.css'

type AlertsChartProps = {
  perDay: ReportDailyCount[]
  period: ReportPeriod
}

const axisLabelCount = 5

function axisMaximum(value: number) {
  if (value <= 4) return 4

  const magnitude = 10 ** Math.floor(Math.log10(value))

  return [1, 2, 2.5, 5, 10].map(factor => factor * magnitude).find(candidate => candidate >= value) ?? 10 * magnitude
}

export default function AlertsChart({ perDay, period }: AlertsChartProps) {
  const peak = perDay.reduce<ReportDailyCount | null>((highest, day) => (!highest || day.count > highest.count ? day : highest), null)
  const maximum = axisMaximum(peak?.count ?? 0)
  const labelStep = Math.max(1, Math.floor((perDay.length - 1) / (axisLabelCount - 1)))
  const labels = perDay.filter((_, index) => index % labelStep === 0)

  return (
    <Card title="Alerts per day" titleId="alerts-per-day" subtitle={`UTC, last ${period} days`} flush>
      <div className={styles.content}>
        {!peak || peak.count === 0 ? (
          <p className={textStyles.note}>No alerts were received in this period.</p>
        ) : (
          <>
            <div className={styles.chart}>
              <div className={styles.yAxis} aria-hidden="true">
                <span>{formatCompact(maximum)}</span>
                <span>{formatCompact(maximum / 2)}</span>
                <span>0</span>
              </div>

              <div className={styles.plot}>
                <div className={styles.gridLines}>
                  <span />
                  <span />
                  <span />
                </div>

                <ol className={[styles.bars, perDay.length > 31 && styles.dense].filter(Boolean).join(' ')} aria-label="Alerts per day">
                  {perDay.map(day => (
                    <li
                      key={day.date}
                      className={[styles.bar, day.date === peak.date && styles.highlight].filter(Boolean).join(' ')}
                      style={{ height: `${(day.count / maximum) * 100}%` }}
                      title={`${formatDay(day.date)}: ${formatNumber(day.count)} alerts`}
                      aria-label={`${formatDay(day.date)}: ${formatNumber(day.count)} alerts`}
                    />
                  ))}
                </ol>
              </div>
            </div>

            <div className={styles.xAxis} aria-hidden="true">
              {labels.map(day => (
                <span key={day.date}>{formatDay(day.date)}</span>
              ))}
            </div>

            <p className={styles.description}>
              Peak on {formatDay(peak.date)}: <strong>{formatNumber(peak.count)} alerts</strong>.
            </p>
          </>
        )}
      </div>
    </Card>
  )
}
