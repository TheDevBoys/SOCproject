'use client'

import { useEffect, useId, useState, type ReactNode } from 'react'
import Button from './Button'
import styles from './FilterPanel.module.css'

type FilterPanelProps = {
  activeCount: number
  hasError?: boolean
  children: ReactNode
}

export default function FilterPanel({ activeCount, hasError = false, children }: FilterPanelProps) {
  const id = useId()
  const [open, setOpen] = useState(false)

  useEffect(() => {
    if (hasError) setOpen(true)
  }, [hasError])

  return (
    <>
      <Button
        variant="secondary"
        className={styles.toggle}
        aria-expanded={open}
        aria-controls={id}
        onClick={() => setOpen(current => !current)}
      >
        Filters{activeCount > 0 && ` (${activeCount} active)`}
      </Button>
      <div id={id} className={[styles.panel, open && styles.open].filter(Boolean).join(' ')}>
        {children}
      </div>
    </>
  )
}
