'use client'

import { useEffect, useState, type SubmitEvent } from 'react'
import Link from 'next/link'
import { useRouter, useSearchParams } from 'next/navigation'
import TextField from '../../../../src/components/ui/TextField'
import Button from '../../../../src/components/ui/Button'
import AuthCard from '../../../../src/components/auth/AuthCard'
import FormError from '../../../../src/components/auth/FormError'
import styles from './AcceptInvitationForm.module.css'
import { ApiError } from '../../../../src/services/api'
import { acceptInvitation, validateInvitation } from '../../../../src/services/invitation'
import type { ValidateInvitationResponse } from '../../../../src/types/invitation'

const MIN_PASSWORD_LENGTH = 12
const MAX_PASSWORD_LENGTH = 256

type State =
  | { status: 'checking' }
  | { status: 'invalid'; message: string }
  | { status: 'error'; message: string }
  | { status: 'ready'; invitation: ValidateInvitationResponse }

export default function AcceptInvitationForm() {
  const router = useRouter()
  const token = useSearchParams().get('token') ?? ''

  const [state, setState] = useState<State>({ status: 'checking' })
  const [attempt, setAttempt] = useState(0)
  const [password, setPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)

  useEffect(() => {
    if (!token) {
      setState({ status: 'invalid', message: 'This invitation link is incomplete. Open the link from your email again.' })
      return
    }

    let active = true
    setState(prev => (prev.status === 'checking' ? prev : { status: 'checking' }))

    validateInvitation(token)
      .then(invitation => {
        if (active) setState({ status: 'ready', invitation })
      })
      .catch((err: unknown) => {
        if (!active) return

        if (err instanceof ApiError && err.status === 400) {
          setState({
            status: 'invalid',
            message: err.message || 'This invitation is invalid, expired or already used.',
          })
          return
        }

        setState({
          status: 'error',
          message: 'Could not check your invitation. Please try again.',
        })
      })

    return () => { active = false }
  }, [token, attempt])

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()

    if (
      password.length < MIN_PASSWORD_LENGTH ||
      password.length > MAX_PASSWORD_LENGTH ||
      password.trim().length === 0
    ) {
      setError('Password must be between 12 and 256 characters and cannot contain only whitespace.')
      return
    }

    if (password !== confirmPassword) {
      setError('The passwords do not match.')
      return
    }

    setError('')
    setLoading(true)

    try {
      await acceptInvitation({ token, password })
      router.replace('/login')
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not activate your account. Please try again.')
    } finally {
      setLoading(false)
    }
  }

  if (state.status === 'checking') {
    return (
      <AuthCard title="Activate your account" titleId="invite-title">
        <p className={styles.text}>Checking your invitation…</p>
      </AuthCard>
    )
  }

  if (state.status === 'invalid') {
    return (
      <AuthCard title="Invitation not valid" titleId="invite-title">
        <FormError message={state.message} />
        <p className={styles.text}>Ask an administrator to send you a new invitation.</p>
        <Link href="/login" className={styles.link}>Back to sign in</Link>
      </AuthCard>
    )
  }

  if (state.status === 'error') {
    return (
      <AuthCard title="Activate your account" titleId="invite-title">
        <FormError message={state.message} />
        <Button
          variant="primary"
          type="button"
          className={styles.submit}
          onClick={() => setAttempt(current => current + 1)}
        >
          Try again
        </Button>
        <Link href="/login" className={styles.link}>Back to sign in</Link>
      </AuthCard>
    )
  }

  const { invitation } = state

  return (
    <AuthCard
      title="Activate your account"
      titleId="invite-title"
      description={<>Welcome, {invitation.name}. Choose a password for <strong>{invitation.email}</strong>.</>}
      note="After this you sign in and link your authenticator app."
    >
      <form onSubmit={handleSubmit}>
        <div className={styles.fields}>
          <TextField
            id="invite-password"
            label="Password"
            type="password"
            autoComplete="new-password"
            placeholder={`At least ${MIN_PASSWORD_LENGTH} characters`}
            required
            minLength={MIN_PASSWORD_LENGTH}
            maxLength={MAX_PASSWORD_LENGTH}
            value={password}
            onChange={e => { setPassword(e.target.value); setError('') }}
          />
          <TextField
            id="invite-password-confirm"
            label="Confirm password"
            type="password"
            autoComplete="new-password"
            required
            maxLength={MAX_PASSWORD_LENGTH}
            value={confirmPassword}
            onChange={e => { setConfirmPassword(e.target.value); setError('') }}
          />
        </div>
        <FormError message={error} />
        <Button variant="primary" type="submit" className={styles.submit} loading={loading}>
          {loading ? 'Activating…' : 'Activate account'}
        </Button>
      </form>
    </AuthCard>
  )
}
