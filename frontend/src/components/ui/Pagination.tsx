import type { ReactNode } from 'react'
import Button from './Button'
import styles from './Pagination.module.css'

type PaginationProps = {
  children: ReactNode
  hasPrevious: boolean
  hasNext: boolean
  onPrevious: () => void
  onNext: () => void
}

export default function Pagination({ children, hasPrevious, hasNext, onPrevious, onNext }: PaginationProps) {
  return (
    <div className={styles.pagination}>
      <p>{children}</p>
      <div className={styles.buttons}>
        <Button variant="secondary" size="small" disabled={!hasPrevious} onClick={onPrevious}>Previous</Button>
        <Button variant="secondary" size="small" disabled={!hasNext} onClick={onNext}>Next</Button>
      </div>
    </div>
  )
}
