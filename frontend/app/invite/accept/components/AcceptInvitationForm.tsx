'use client'

import { useEffect, useState, type SubmitEvent } from 'react'
import { useRouter, useSearchParams } from 'next/navigation'
import Button from '../../../../src/components/ui/Button'
import AuthCard from '../../../../src/components/auth/AuthCard'
import AuthLink from '../../../../src/components/auth/AuthLink'
import NewPasswordFields from '../../../../src/components/auth/NewPasswordFields'
import Message from '../../../../src/components/ui/Message'
import styles from '../../../../src/components/auth/AuthForm.module.css'
import { ApiError } from '../../../../src/services/api'
import { acceptInvitation, validateInvitation } from '../../../../src/services/invitation'
import { minPasswordLength, newPasswordError } from '../../../../src/utils/passwords'
import type { ValidateInvitationResponse } from '../../../../src/types/invitation'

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

    const passwordError = newPasswordError(password, confirmPassword)
    if (passwordError) {
      setError(passwordError)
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
        <Message layout="text">{state.message}</Message>
        <p className={styles.text}>Ask an administrator to send you a new invitation.</p>
        <AuthLink href="/login">Back to sign in</AuthLink>
      </AuthCard>
    )
  }

  if (state.status === 'error') {
    return (
      <AuthCard title="Activate your account" titleId="invite-title">
        <Message layout="text">{state.message}</Message>
        <Button
          variant="primary"
          type="button"
          className={styles.submit}
          onClick={() => setAttempt(current => current + 1)}
        >
          Try again
        </Button>
        <AuthLink href="/login">Back to sign in</AuthLink>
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
          <NewPasswordFields
            id="invite-password"
            label="Password"
            confirmationLabel="Confirm password"
            minLength={minPasswordLength}
            password={password}
            confirmation={confirmPassword}
            onPasswordChange={value => { setPassword(value); setError('') }}
            onConfirmationChange={value => { setConfirmPassword(value); setError('') }}
          />
        </div>
        <Message layout="text">{error}</Message>
        <Button variant="primary" type="submit" className={styles.submit} loading={loading}>
          {loading ? 'Activating…' : 'Activate account'}
        </Button>
      </form>
    </AuthCard>
  )
}
