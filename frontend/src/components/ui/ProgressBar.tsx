import styles from './ProgressBar.module.css'

export type ProgressTone = 'blue' | 'green' | 'yellow' | 'orange' | 'red' | 'gray' | 'purple'

// The value is always shown as text next to the bar, so screen readers skip it.
export default function ProgressBar({ percent, tone = 'blue' }: { percent: number; tone?: ProgressTone }) {
  return (
    <div className={styles.track} aria-hidden="true">
      <div className={[styles.fill, styles[tone]].join(' ')} style={{ width: `${percent}%` }} />
    </div>
  )
}
