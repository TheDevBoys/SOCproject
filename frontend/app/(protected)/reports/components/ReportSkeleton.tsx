import styles from './ReportSkeleton.module.css'

export default function ReportSkeleton() {
  return (
    <div className={styles.skeleton} role="status" aria-label="Loading report">
      <div className={styles.metrics}>
        {Array.from({ length: 4 }, (_, index) => (
          <span key={index} className={[styles.block, styles.metric].join(' ')} />
        ))}
      </div>
      <div className={styles.overview}>
        <span className={[styles.block, styles.panel].join(' ')} />
        <span className={[styles.block, styles.panel].join(' ')} />
      </div>
      <span className={[styles.block, styles.wide].join(' ')} />
    </div>
  )
}
