'use client'

import { useState, type FormEvent } from 'react'
import Button from '../../../../src/components/ui/Button'
import { resetUserMfa } from '../../../../src/services/users'
import type { User } from '../../../../src/types/user'
import Dialog, { DialogActions, DialogBody, DialogForm } from '../../../../src/components/ui/Dialog'
import TextArea from '../../../../src/components/ui/TextArea'
import TextField from '../../../../src/components/ui/TextField'

const minimumReasonLength = 10

export default function ResetMfaDialog({ user, onClose }: { user: User; onClose: () => void }) {
  const [reason, setReason] = useState('')
  const [identityVerified, setIdentityVerified] = useState(false)
  const [code, setCode] = useState('')
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [result, setResult] = useState<string | null>(null)

  function review(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (reason.trim().length < minimumReasonLength) {
      setError(`Describe the reason in at least ${minimumReasonLength} characters.`)
      return
    }
    if (!identityVerified) {
      setError('Confirm that you have verified the identity of this user.')
      return
    }
    if (!/^\d{6}$/.test(code)) {
      setError('Enter the 6-digit code from your own authenticator app.')
      return
    }
    setError('')
    setConfirming(true)
  }

  async function confirm() {
    setBusy(true)
    setError('')
    try {
      setResult(await resetUserMfa(user.id, { reason: reason.trim(), identityVerified, administratorCode: code }))
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not reset MFA.')
      setConfirming(false)
      setCode('')
    } finally {
      setBusy(false)
    }
  }

  if (result) {
    return (
      <Dialog title="MFA reset" description={user.email} onClose={onClose}>
        <DialogBody>
          <p>{result}</p>
          <p>{user.name} has been signed out everywhere and received an email about this change.</p>
          <DialogActions>
            <Button data-autofocus onClick={onClose}>Close</Button>
          </DialogActions>
        </DialogBody>
      </Dialog>
    )
  }

  return (
    <Dialog title={`Reset MFA for ${user.name}?`} description={user.email} busy={busy} onClose={onClose}>
      <DialogForm onSubmit={review}>
        <p>
          The authenticator app of <strong>{user.email}</strong> stops working immediately. All their sessions are signed out,
          open password reset links are cancelled, and they must link a new authenticator app at their next sign-in.
        </p>
        <TextArea label="Reason" disabled={busy || confirming} required minLength={minimumReasonLength} maxLength={500} rows={3}
          value={reason} onChange={event => { setReason(event.target.value); setError('') }} data-autofocus />
        <label>
          <input type="checkbox" disabled={busy || confirming} checked={identityVerified}
            onChange={event => { setIdentityVerified(event.target.checked); setError('') }} />{' '}
          I have verified the identity of this user through a trusted channel.
        </label>
        <TextField label="Your authenticator code" disabled={busy || confirming} required inputMode="numeric"
          autoComplete="one-time-code" pattern="\d{6}" maxLength={6} value={code}
          onChange={event => { setCode(event.target.value.replace(/\D/g, '')); setError('') }} />
        {confirming && (
          <p role="alert"><strong>Are you sure?</strong> This cannot be undone.</p>
        )}
        <DialogActions error={error}>
          <Button variant="secondary" disabled={busy} onClick={confirming ? () => setConfirming(false) : onClose}>
            {confirming ? 'Back' : 'Cancel'}
          </Button>
          {confirming ? (
            <Button type="button" loading={busy} variant="danger" onClick={confirm}>Reset MFA</Button>
          ) : (
            <Button type="submit">Continue</Button>
          )}
        </DialogActions>
      </DialogForm>
    </Dialog>
  )
}
