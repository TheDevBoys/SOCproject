'use client'

import { useEffect, useRef, useState, type SubmitEvent } from 'react'
import Link from 'next/link'
import { useRouter } from 'next/navigation'
import Button from '../../../../src/components/ui/Button'
import AuthCard from '../../../../src/components/auth/AuthCard'
import CodeInput, { CODE_LENGTH, emptyCode } from '../../components/CodeInput'
import FormError from '../../../../src/components/auth/FormError'
import styles from './VerificationForm.module.css'
import { getMfaSetup, verifyMfa } from '../../../../src/services/auth'

type SessionStatus = 'checking' | 'ready' | 'error'

export default function VerificationForm() {
  const router = useRouter()
  const inputs = useRef<(HTMLInputElement | null)[]>([])

  const [digits, setDigits] = useState<string[]>(emptyCode)
  const [sessionStatus, setSessionStatus] = useState<SessionStatus>('checking')
  const [sessionError, setSessionError] = useState('')
  const [sessionAttempt, setSessionAttempt] = useState(0)
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)

  useEffect(() => {
    let active = true

    getMfaSetup()
      .then(result => {
        if (!active) return

        if (!result) {
          router.replace('/login')
          return
        }

        if (result.setupRequired) {
          router.replace('/login/2fa-setup')
          return
        }

        setSessionStatus('ready')
      })
      .catch(() => {
        if (!active) return
        setSessionError('Could not reach the server. Please try again later.')
        setSessionStatus('error')
      })

    return () => { active = false }
  }, [router, sessionAttempt])

  useEffect(() => {
    if (sessionStatus === 'ready') inputs.current[0]?.focus()
  }, [sessionStatus])

  function handleRetrySession() {
    setSessionStatus('checking')
    setSessionError('')
    setSessionAttempt(attempt => attempt + 1)
  }

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    if (sessionStatus !== 'ready') return

    const code = digits.join('')

    if (code.length !== CODE_LENGTH) {
      setError('Enter all 6 digits.')
      return
    }

    setError('')
    setLoading(true)

    try {
      const result = await verifyMfa(code)

      if (result.status === 'verified') {
        router.replace('/dashboard')
        return
      }

      if (result.status === 'session_expired') {
        router.replace('/login')
        return
      }

      if (result.status === 'rate_limited') {
        setError(result.message)
        return
      }

      setError('Invalid or expired code. Try the newest code in your app.')
      setDigits(emptyCode())
      inputs.current[0]?.focus()
    } catch {
      setError('Could not reach the server. Please try again later.')
    } finally {
      setLoading(false)
    }
  }

  return (
    <AuthCard
      title="Verification code"
      titleId="verification-title"
      description="Open your authenticator app and enter the 6-digit code."
      descriptionId="verification-description"
      note="Too many failed attempts lock the account for a while. Every failed attempt is written to the audit log."
    >
      {sessionStatus === 'checking' ? (
        <p className={styles.status}>Checking your session…</p>
      ) : sessionStatus === 'error' ? (
        <>
          <FormError message={sessionError} />
          <Button
            variant="primary"
            type="button"
            className={styles.verify}
            onClick={handleRetrySession}
          >
            Try again
          </Button>
        </>
      ) : (
        <form onSubmit={handleSubmit}>
          <CodeInput
            digits={digits}
            onChange={next => { setDigits(next); setError('') }}
            inputsRef={inputs}
            describedBy="verification-description"
          />
          <FormError message={error} />
          <Button variant="primary" type="submit" className={styles.verify} loading={loading}>
            {loading ? 'Verifying…' : 'Verify'}
          </Button>
        </form>
      )}
      <div className={styles.actions}>
        <p className={styles.help}>Don&apos;t have the code anymore? Contact your administrator</p>
        <Link href="/login">Back to sign in</Link>
      </div>
    </AuthCard>
  )
}
