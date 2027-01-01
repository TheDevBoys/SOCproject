import type { ReactNode } from 'react'
import styles from './Button.module.css'

// A normal link: the browser downloads the file with the session cookie.
export default function DownloadLink({ href, children }: { href: string; children: ReactNode }) {
  return (
    <a className={[styles.button, styles.secondary, styles.link].join(' ')} href={href} download>
      {children}
    </a>
  )
}
