'use client'

import { useEffect, useState } from 'react'
import { useRouter } from 'next/navigation'
import Button from '../../../../src/components/ui/Button'
import AuthCard from '../../../../src/components/auth/AuthCard'
import MfaCodeForm from '../../components/MfaCodeForm'
import AuthLink from '../../../../src/components/auth/AuthLink'
import formStyles from '../../../../src/components/auth/AuthForm.module.css'
import Message from '../../../../src/components/ui/Message'
import styles from './VerificationForm.module.css'
import { getMfaSetup } from '../../../../src/services/auth'

type SessionStatus = 'checking' | 'ready' | 'error'

export default function VerificationForm() {
  const router = useRouter()

  const [sessionStatus, setSessionStatus] = useState<SessionStatus>('checking')
  const [sessionError, setSessionError] = useState('')
  const [sessionAttempt, setSessionAttempt] = useState(0)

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

  function handleRetrySession() {
    setSessionStatus('checking')
    setSessionError('')
    setSessionAttempt(attempt => attempt + 1)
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
        <p className={formStyles.text}>Checking your session…</p>
      ) : sessionStatus === 'error' ? (
        <>
          <Message layout="text">{sessionError}</Message>
          <Button
            variant="primary"
            type="button"
            className={formStyles.submit}
            onClick={handleRetrySession}
          >
            Try again
          </Button>
        </>
      ) : (
        <MfaCodeForm submitLabel="Verify" describedBy="verification-description" focusOnOpen />
      )}
      <div className={styles.actions}>
        <p className={formStyles.text}>Don&apos;t have the code anymore? Contact your administrator</p>
        <AuthLink href="/login">Back to sign in</AuthLink>
      </div>
    </AuthCard>
  )
}
