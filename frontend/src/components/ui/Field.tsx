import type { ReactNode } from 'react'
import styles from './Field.module.css'

export type FieldProps = {
  label?: string
  hint?: ReactNode
  error?: string
  containerClassName?: string
}

export function describedBy(id: string, { hint, error }: FieldProps, existing?: string) {
  return [existing, hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ') || undefined
}

export default function Field({ id, label, hint, error, containerClassName, children }: FieldProps & {
  id: string
  children: ReactNode
}) {
  return (
    <div className={[styles.field, containerClassName].filter(Boolean).join(' ')}>
      {label && <label className={styles.label} htmlFor={id}>{label}</label>}
      {children}
      {hint && <span id={`${id}-hint`} className={styles.hint}>{hint}</span>}
      {error && <span id={`${id}-error`} className={styles.error} role="alert">{error}</span>}
    </div>
  )
}
