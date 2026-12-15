'use client'

import { useEffect, useRef, useState, type SubmitEvent } from 'react'
import Link from 'next/link'
import TextField from '../../../src/components/ui/TextField'
import Button from '../../../src/components/ui/Button'
import AuthCard from '../../../src/components/auth/AuthCard'
import FormError from '../../../src/components/auth/FormError'
import styles from '../../invite/accept/components/AcceptInvitationForm.module.css'
import { resetPassword, validateResetToken } from '../../../src/services/auth'

const MIN_PASSWORD_LENGTH = 12

type State =
  | { status: 'checking' }
  | { status: 'invalid' }
  | { status: 'expired' }
  | { status: 'ready'; token: string }
  | { status: 'completed'; message: string }

function readToken() {
  const fragment = new URLSearchParams(window.location.hash.slice(1))
  const token = fragment.get('token') ?? ''
  if (window.location.hash) {
    window.history.replaceState(null, '', window.location.pathname)
  }
  return token
}

export default function ResetPasswordForm() {
  const tokenRef = useRef<string | null>(null)
  const [state, setState] = useState<State>({ status: 'checking' })
  const [password, setPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)

  useEffect(() => {
    const token = tokenRef.current ??= readToken()
    if (!token) {
      setState({ status: 'invalid' })
      return
    }

    let active = true
    validateResetToken(token)
      .then(result => {
        if (!active) return
        setState(result === 'Valid' ? { status: 'ready', token } : { status: result === 'Expired' ? 'expired' : 'invalid' })
      })
      .catch(() => {
        if (active) setState({ status: 'ready', token })
      })

    return () => { active = false }
  }, [])

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    if (state.status !== 'ready') return

    if (password.length < MIN_PASSWORD_LENGTH) {
      setError(`Your password must be at least ${MIN_PASSWORD_LENGTH} characters long.`)
      return
    }

    if (password !== confirmPassword) {
      setError('The passwords do not match.')
      return
    }

    setError('')
    setLoading(true)

    try {
      const result = await resetPassword(state.token, password, confirmPassword)
      if (result.status === 'completed') {
        setState({ status: 'completed', message: result.message })
      } else if (result.status === 'expired' || result.status === 'invalid') {
        setState({ status: result.status })
      } else {
        setError(result.message)
      }
    } catch {
      setError('Could not reach the server. Please try again later.')
    } finally {
      setLoading(false)
    }
  }

  if (state.status === 'checking') {
    return (
      <AuthCard title="Choose a new password" titleId="reset-title" size="compact">
        <p className={styles.text}>Checking your reset link…</p>
      </AuthCard>
    )
  }

  if (state.status === 'invalid' || state.status === 'expired') {
    return (
      <AuthCard title={state.status === 'expired' ? 'Reset link expired' : 'Reset link not valid'} titleId="reset-title" size="compact">
        <FormError
          message={state.status === 'expired'
            ? 'This reset link has expired. Request a new one.'
            : 'This reset link is invalid or has already been used.'}
        />
        <Link href="/forgot-password" className={styles.link}>Request a new link</Link>
        <p className={styles.text}><Link href="/login" className={styles.link}>Back to sign in</Link></p>
      </AuthCard>
    )
  }

  if (state.status === 'completed') {
    return (
      <AuthCard title="Password changed" titleId="reset-title" size="compact">
        <p className={styles.text}>{state.message}</p>
        <Link href="/login" className={styles.link}>Go to sign in</Link>
      </AuthCard>
    )
  }

  return (
    <AuthCard
      title="Choose a new password"
      titleId="reset-title"
      size="compact"
      note="Your authenticator app stays linked. You need it when you sign in."
    >
      <form onSubmit={handleSubmit}>
        <div className={styles.fields}>
          <TextField
            id="reset-password"
            label="New password"
            type="password"
            autoComplete="new-password"
            placeholder={`At least ${MIN_PASSWORD_LENGTH} characters`}
            required
            minLength={MIN_PASSWORD_LENGTH}
            maxLength={256}
            value={password}
            onChange={e => { setPassword(e.target.value); setError('') }}
          />
          <TextField
            id="reset-password-confirm"
            label="Confirm new password"
            type="password"
            autoComplete="new-password"
            required
            maxLength={256}
            value={confirmPassword}
            onChange={e => { setConfirmPassword(e.target.value); setError('') }}
          />
        </div>
        <FormError message={error} />
        <Button variant="primary" type="submit" className={styles.submit} loading={loading}>
          {loading ? 'Saving…' : 'Reset password'}
        </Button>
      </form>
    </AuthCard>
  )
}
