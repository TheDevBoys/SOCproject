import type { HTMLAttributes } from 'react'
import styles from './EmptyText.module.css'

export default function EmptyText(props: HTMLAttributes<HTMLParagraphElement>) {
  return <p {...props} className={styles.empty} />
}
