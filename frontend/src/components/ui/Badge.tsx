import type { HTMLAttributes } from 'react'
import styles from './Badge.module.css'

export type BadgeTone = 'gray' | 'outline' | 'green' | 'yellow' | 'orange' | 'red' | 'blue' | 'purple'

type BadgeProps = HTMLAttributes<HTMLSpanElement> & {
  tone?: BadgeTone
  count?: boolean
}

export default function Badge({ tone = 'gray', count = false, className, ...props }: BadgeProps) {
  return (
    <span
      {...props}
      className={[styles.badge, styles[tone], count && styles.count, className].filter(Boolean).join(' ')}
    />
  )
}
