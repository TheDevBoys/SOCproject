import Skeleton from '../../../../src/components/ui/Skeleton'
import styles from './ReportSkeleton.module.css'

export default function ReportSkeleton() {
  return (
    <div className={styles.skeleton} role="status" aria-label="Loading report">
      <div className={styles.metrics}>
        {Array.from({ length: 4 }, (_, index) => (
          <Skeleton key={index} className={styles.metric} />
        ))}
      </div>
      <div className={styles.overview}>
        <Skeleton className={styles.panel} />
        <Skeleton className={styles.panel} />
      </div>
      <Skeleton className={styles.wide} />
    </div>
  )
}
