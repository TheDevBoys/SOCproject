import Card from '../../../../src/components/ui/Card'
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
    <Card title={title} titleId={titleId} subtitle={subtitle} flush>
      <div className={styles.content}>
        {maximum === 0 ? (
          <p className={styles.empty}>{emptyText}</p>
        ) : (
          <>
            <ul className={styles.list}>
              {visibleItems.map(item => (
                <li key={item.key} className={styles.row}>
                  <span className={styles.label}>{item.label}</span>
                  <span className={styles.track} aria-hidden="true">
                    <span className={styles.fill} style={{ width: `${(item.count / maximum) * 100}%` }} />
                  </span>
                  <strong>{formatNumber(item.count)}</strong>
                </li>
              ))}
            </ul>
            {hiddenCount > 0 && (
              <p className={styles.note}>{formatNumber(hiddenCount)} more not shown.</p>
            )}
          </>
        )}
      </div>
    </Card>
  )
}
