import styles from './MetricCards.module.css'

export type Metric = {
  label: string
  value: string | number
  detail: string
  tone?: 'default' | 'risk' | 'muted'
}

export default function MetricCards({ metrics }: { metrics: Metric[] }) {
  return (
    <dl className={styles.metrics}>
      {metrics.map(({ label, value, detail, tone = 'default' }) => (
        <div key={label} className={styles.metric}>
          <dt>{label}</dt>
          <dd>
            <strong className={styles[tone]}>{value}</strong>
            <span>{detail}</span>
          </dd>
        </div>
      ))}
    </dl>
  )
}
