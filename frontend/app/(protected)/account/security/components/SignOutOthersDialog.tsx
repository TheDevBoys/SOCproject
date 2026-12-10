'use client'

import { useEffect, useId, useRef } from 'react'
import Button from '../../../../../src/components/ui/Button'
import styles from './SignOutOthersDialog.module.css'

export default function SignOutOthersDialog({ count, busy, onConfirm, onClose }: {
  count: number
  busy: boolean
  onConfirm: () => void
  onClose: () => void
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  const heading = useId()
  const description = useId()

  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    return () => element?.close()
  }, [])

  return (
    <dialog ref={dialog} className={styles.dialog} aria-labelledby={heading} aria-describedby={description}
      onCancel={event => {
        event.preventDefault()
        if (!busy) onClose()
      }}>
      <div className={styles.header}>
        <h2 id={heading} className={styles.title}>Sign out all other sessions?</h2>
        <button type="button" className={styles.close} aria-label="Close dialog" disabled={busy} onClick={onClose}>×</button>
      </div>
      <p id={description} className={styles.body}>
        {count === 1 ? '1 other session' : `${count} other sessions`} will be signed out and must sign in again.
        This session stays signed in.
      </p>
      <div className={styles.actions}>
        <Button variant="secondary" disabled={busy} onClick={onClose}>Cancel</Button>
        <Button className={styles.danger} loading={busy} onClick={onConfirm}>
          {busy ? 'Signing out…' : 'Sign out other sessions'}
        </Button>
      </div>
    </dialog>
  )
}
