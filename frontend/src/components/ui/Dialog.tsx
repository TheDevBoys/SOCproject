'use client'

import { useEffect, useId, useRef, type FormHTMLAttributes, type MouseEvent, type ReactNode } from 'react'
import Message from './Message'
import styles from './Dialog.module.css'

// The backdrop belongs to the dialog element, so compare the position with the visible box.
function isOutside(event: MouseEvent<HTMLDialogElement>) {
  if (event.target !== event.currentTarget) return false

  const { left, right, top, bottom } = event.currentTarget.getBoundingClientRect()
  return event.clientX < left || event.clientX > right || event.clientY < top || event.clientY > bottom
}

type DialogProps = {
  title: string
  description?: string
  busy?: boolean
  onClose: () => void
  children: ReactNode
}

export default function Dialog({ title, description, busy = false, onClose, children }: DialogProps) {
  const dialog = useRef<HTMLDialogElement>(null)
  const pressedOutside = useRef(false)
  const heading = useId()
  const descriptionId = useId()

  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    // React's autoFocus runs while the dialog is still closed, so it does nothing and
    // showModal() focuses the close button. A field marked with data-autofocus gets it instead.
    element?.querySelector<HTMLElement>('[data-autofocus]')?.focus()
    return () => element?.close()
  }, [])

  return (
    <dialog ref={dialog} className={styles.dialog} aria-labelledby={heading}
      aria-describedby={description ? descriptionId : undefined}
      onCancel={event => {
        event.preventDefault()
        if (!busy) onClose()
      }}
      onPointerDown={event => {
        pressedOutside.current = isOutside(event)
      }}
      onClick={event => {
        // Only a click that starts and ends outside closes the dialog. Selecting text and
        // releasing the mouse outside also gives a click on the dialog element.
        if (!busy && pressedOutside.current && isOutside(event)) onClose()
      }}>
      <div className={styles.header}>
        <div>
          <h2 id={heading} className={styles.title}>{title}</h2>
          {description && <p id={descriptionId} className={styles.description}>{description}</p>}
        </div>
        <button type="button" className={styles.close} aria-label="Close dialog"
          disabled={busy} onClick={onClose}>×</button>
      </div>
      {children}
    </dialog>
  )
}

export function DialogForm(props: FormHTMLAttributes<HTMLFormElement>) {
  return <form {...props} className={styles.body} />
}

export function DialogBody({ children }: { children: ReactNode }) {
  return <div className={styles.body}>{children}</div>
}

export function DialogActions({ error, children }: { error?: string | null; children: ReactNode }) {
  return (
    <div className={styles.actions}>
      {error && <div className={styles.error}><Message>{error}</Message></div>}
      {children}
    </div>
  )
}
