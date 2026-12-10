import ReportSkeleton from './components/ReportSkeleton'
import styles from './page.module.css'

export default function Loading() {
  return (
    <main className={styles.main}>
      <div className={styles.reportsHeader}>
        <div>
          <h1>SOC reports</h1>
          <p>How the SOC performs over a longer period. The dashboard shows what is happening now; this page shows the trend.</p>
        </div>
      </div>
      <ReportSkeleton />
    </main>
  )
}
