'use client'

import { useState, type SubmitEvent } from 'react'
import TextField from '../../../src/components/ui/TextField'
import Button from '../../../src/components/ui/Button'
import AuthCard from '../../../src/components/auth/AuthCard'
import AuthLink from '../../../src/components/auth/AuthLink'
import Message from '../../../src/components/ui/Message'
import styles from '../../../src/components/auth/AuthForm.module.css'
import { requestPasswordReset } from '../../../src/services/auth'

export default function ForgotPasswordForm() {
  const [email, setEmail] = useState('')
  const [error, setError] = useState('')
  const [sentMessage, setSentMessage] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    setError('')
    setLoading(true)

    try {
      setSentMessage(await requestPasswordReset(email.trim()))
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not send the request. Please try again later.')
    } finally {
      setLoading(false)
    }
  }

  if (sentMessage) {
    return (
      <AuthCard title="Check your email" titleId="forgot-title" size="compact">
        <p className={styles.text}>{sentMessage}</p>
        <p className={styles.text}>The link is valid for 15 minutes and can be used once.</p>
        <AuthLink href="/login">Back to sign in</AuthLink>
      </AuthCard>
    )
  }

  return (
    <AuthCard
      title="Forgot password"
      titleId="forgot-title"
      size="compact"
      description="Enter the email address of your account."
      note="After resetting you sign in again with your new password and your authenticator app."
    >
      <form onSubmit={handleSubmit}>
        <div className={styles.fields}>
          <TextField
            id="forgot-email"
            label="Email address"
            type="email"
            autoComplete="username"
            placeholder="name@organisation.com"
            required
            maxLength={256}
            value={email}
            onChange={e => { setEmail(e.target.value); setError('') }}
          />
        </div>
        <Message layout="text">{error}</Message>
        <Button variant="primary" type="submit" className={styles.submit} loading={loading}>
          {loading ? 'Sending…' : 'Send reset link'}
        </Button>
        <AuthLink href="/login">Back to sign in</AuthLink>
      </form>
    </AuthCard>
  )
}
