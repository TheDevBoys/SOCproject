'use client'

import { useEffect, useRef, useState, type SubmitEvent } from 'react'
import Button from '../../../src/components/ui/Button'
import AuthCard from '../../../src/components/auth/AuthCard'
import AuthLink from '../../../src/components/auth/AuthLink'
import NewPasswordFields from '../../../src/components/auth/NewPasswordFields'
import Message from '../../../src/components/ui/Message'
import styles from '../../../src/components/auth/AuthForm.module.css'
import { resetPassword, validateResetToken } from '../../../src/services/auth'
import { minPasswordLength, newPasswordError } from '../../../src/utils/passwords'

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

    const passwordError = newPasswordError(password, confirmPassword)
    if (passwordError) {
      setError(passwordError)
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
        <Message layout="text">
          {state.status === 'expired'
            ? 'This reset link has expired. Request a new one.'
            : 'This reset link is invalid or has already been used.'}
        </Message>
        <AuthLink href="/forgot-password">Request a new link</AuthLink>
        <p className={styles.text}><AuthLink href="/login">Back to sign in</AuthLink></p>
      </AuthCard>
    )
  }

  if (state.status === 'completed') {
    return (
      <AuthCard title="Password changed" titleId="reset-title" size="compact">
        <p className={styles.text}>{state.message}</p>
        <AuthLink href="/login">Go to sign in</AuthLink>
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
          <NewPasswordFields
            id="reset-password"
            minLength={minPasswordLength}
            password={password}
            confirmation={confirmPassword}
            onPasswordChange={value => { setPassword(value); setError('') }}
            onConfirmationChange={value => { setConfirmPassword(value); setError('') }}
          />
        </div>
        <Message layout="text">{error}</Message>
        <Button variant="primary" type="submit" className={styles.submit} loading={loading}>
          {loading ? 'Saving…' : 'Reset password'}
        </Button>
      </form>
    </AuthCard>
  )
}
