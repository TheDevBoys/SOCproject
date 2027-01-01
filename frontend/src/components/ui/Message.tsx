import type { ReactNode } from 'react'
import styles from './Message.module.css'

type MessageProps = {
  tone?: 'error' | 'success'
  layout?: 'block' | 'inset' | 'text'
  children?: ReactNode
}

export default function Message({ tone = 'error', layout = 'block', children }: MessageProps) {
  if (!children) return null

  return (
    <div role={tone === 'error' ? 'alert' : 'status'} className={[styles.message, styles[tone], styles[layout]].join(' ')}>
      {children}
    </div>
  )
}
