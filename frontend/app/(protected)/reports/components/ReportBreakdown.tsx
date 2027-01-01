import Card from '../../../../src/components/ui/Card'
import ProgressBar from '../../../../src/components/ui/ProgressBar'
import textStyles from '../../../../src/components/ui/Text.module.css'
import { formatNumber } from '../format'
import styles from './ReportBreakdown.module.css'

type BreakdownItem = {
  key: string
  label: string
  count: number
}

type ReportBreakdownProps = {
  title: string
  titleId: string
  subtitle?: string
  items: BreakdownItem[]
  emptyText: string
  limit?: number
}

export default function ReportBreakdown({ title, titleId, subtitle, items, emptyText, limit }: ReportBreakdownProps) {
  const maximum = Math.max(0, ...items.map(item => item.count))
  const visibleItems = limit ? items.slice(0, limit) : items
  const hiddenCount = items.length - visibleItems.length

  return (
    <Card title={title} titleId={titleId} subtitle={subtitle}>
      {maximum === 0 ? (
        <p className={textStyles.note}>{emptyText}</p>
      ) : (
        <>
          <ul className={styles.list}>
            {visibleItems.map(item => (
              <li key={item.key} className={styles.row}>
                <span className={styles.label}>{item.label}</span>
                <ProgressBar percent={(item.count / maximum) * 100} />
                <strong>{formatNumber(item.count)}</strong>
              </li>
            ))}
          </ul>
          {hiddenCount > 0 && (
            <p className={[textStyles.note, styles.note].join(' ')}>{formatNumber(hiddenCount)} more not shown.</p>
          )}
        </>
      )}
    </Card>
  )
}
