'use client'

import { useEffect, useId, useRef, type MouseEvent, type ReactNode } from 'react'
import styles from '../page.module.css'

// The backdrop belongs to the dialog element, so compare the position with the visible box.
function isOutside(event: MouseEvent<HTMLDialogElement>) {
  if (event.target !== event.currentTarget) return false

  const { left, right, top, bottom } = event.currentTarget.getBoundingClientRect()
  return event.clientX < left || event.clientX > right || event.clientY < top || event.clientY > bottom
}

export default function UserDialog({ title, description, busy = false, onClose, children }: {
  title: string
  description?: string
  busy?: boolean
  onClose: () => void
  children: ReactNode
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  const pressedOutside = useRef(false)
  const heading = useId()
  const descriptionId = useId()

  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    // React's autoFocus runs while the dialog is still closed, so it does nothing and
    // showModal() focuses the close button. Mark the field that should get focus with
    // data-autofocus instead. autoFocus does work on something that appears later.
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
      <div className={styles.dialogHeader}>
        <div>
          <h2 id={heading} className={styles.dialogTitle}>{title}</h2>
          {description && <p id={descriptionId} className={styles.dialogDescription}>{description}</p>}
        </div>
        <button type="button" className={styles.dialogClose} aria-label="Close dialog"
          disabled={busy} onClick={onClose}>×</button>
      </div>
      {children}
    </dialog>
  )
}
