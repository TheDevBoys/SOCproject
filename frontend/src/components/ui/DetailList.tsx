import type { ReactNode } from 'react'
import styles from './DetailList.module.css'

export default function DetailList({ items }: { items: { label: string; value: ReactNode }[] }) {
  return (
    <dl className={styles.details}>
      {items.map(({ label, value }) => (
        <div key={label}>
          <dt>{label}</dt>
          <dd>{value}</dd>
        </div>
      ))}
    </dl>
  )
}
