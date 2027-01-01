import type { CSSProperties, ReactNode } from 'react'
import styles from './Table.module.css'

type TableProps = {
  label?: string
  minWidth?: number
  className?: string
  children: ReactNode
}

// Scrolls sideways when it does not fit. On a phone every row becomes a card.
export default function Table({ label, minWidth, className, children }: TableProps) {
  return (
    <div className={styles.scroll} {...(label && { role: 'region', 'aria-label': label, tabIndex: 0 })}>
      <table
        className={[styles.table, styles.cards, className].filter(Boolean).join(' ')}
        style={minWidth ? { '--table-min-width': `${minWidth}px` } as CSSProperties : undefined}
        role="table"
      >
        {children}
      </table>
    </div>
  )
}
