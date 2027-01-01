import Link from 'next/link'
import type { ButtonHTMLAttributes, ComponentProps } from 'react'
import styles from './TextLink.module.css'

export default function TextLink({ className, ...props }: ComponentProps<typeof Link>) {
  return <Link {...props} className={[styles.link, className].filter(Boolean).join(' ')} />
}

export function LinkButton({ type = 'button', className, ...props }: ButtonHTMLAttributes<HTMLButtonElement>) {
  return <button {...props} type={type} className={[styles.link, styles.button, className].filter(Boolean).join(' ')} />
}
