import type { ButtonHTMLAttributes } from 'react'
import styles from './Button.module.css'

type ButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: 'primary' | 'secondary' | 'danger' | 'dangerOutline' | 'warning' | 'warningOutline'
  size?: 'normal' | 'small'
  fullWidth?: boolean
  loading?: boolean
}

export default function Button({
  type = 'button',
  variant = 'primary',
  size = 'normal',
  className,
  fullWidth = false,
  loading = false,
  disabled,
  children,
  ...props
}: ButtonProps) {
  return (
    <button
      {...props}
      type={type}
      className={[styles.button, styles[variant], size === 'small' && styles.small, fullWidth && styles.fullWidth, className]
        .filter(Boolean)
        .join(' ')}
      disabled={disabled || loading}
      aria-busy={loading || props['aria-busy']}
    >
      {children}
    </button>
  )
}
