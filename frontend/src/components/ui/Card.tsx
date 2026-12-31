import type { ReactNode } from 'react'
import styles from './Card.module.css'

type CardProps = {
  subtitle?: string
  badge?: ReactNode
  actions?: ReactNode
  tone?: 'default' | 'yellow'
  children: ReactNode
  className?: string
  flush?: boolean
} & (
  | { title: string; titleId: string; label?: never }
  | { title?: never; titleId?: never; label: string }
)

export default function Card({ title, titleId, label, subtitle, badge, actions, tone = 'default', children, className, flush = false }: CardProps) {
  return (
    <section
      className={[styles.card, tone === 'yellow' && styles.yellow, className].filter(Boolean).join(' ')}
      aria-labelledby={titleId}
      aria-label={label}
    >
      {title && (
        <header className={styles.header}>
          <h2 id={titleId}>{title}</h2>
          {subtitle && <span className={styles.subtitle}>{subtitle}</span>}
          {badge}
          {actions && <div className={styles.actions}>{actions}</div>}
        </header>
      )}
      <div className={flush ? undefined : styles.body}>{children}</div>
    </section>
  )
}
