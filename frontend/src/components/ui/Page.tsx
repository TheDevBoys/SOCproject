import type { ReactNode } from 'react'
import styles from './Page.module.css'

export default function Page({ className, children }: { className?: string; children: ReactNode }) {
  return <main className={[styles.page, className].filter(Boolean).join(' ')}>{children}</main>
}

export function PageHeader({ title, description, children }: {
  title: string
  description?: ReactNode
  children?: ReactNode
}) {
  return (
    <div className={styles.header}>
      <div>
        <h1>{title}</h1>
        {description && <p>{description}</p>}
      </div>
      {children && <div className={styles.actions}>{children}</div>}
    </div>
  )
}
