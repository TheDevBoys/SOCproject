'use client'

import { useEffect, useState } from 'react'
import { useRouter } from 'next/navigation'
import { QRCodeSVG } from 'qrcode.react'
import AuthCard from '../../../../src/components/auth/AuthCard'
import MfaCodeForm from '../../components/MfaCodeForm'
import AuthLink from '../../../../src/components/auth/AuthLink'
import Message from '../../../../src/components/ui/Message'
import styles from './MfaSetupForm.module.css'
import { getMfaSetup } from '../../../../src/services/auth'
import type { MfaSetup } from '../../../../src/types/auth'

export default function MfaSetupForm() {
  const router = useRouter()

  const [setup, setSetup] = useState<MfaSetup | null>(null)
  const [error, setError] = useState('')

  useEffect(() => {
    let active = true

    getMfaSetup()
      .then(result => {
        if (!active) return

        if (!result) {
          router.replace('/login')
          return
        }

        if (!result.setupRequired) {
          router.replace('/login/2fa')
          return
        }

        setSetup(result)
      })
      .catch(() => {
        if (active) setError('Could not load the two-factor setup. Please try again later.')
      })

    return () => { active = false }
  }, [router])

  return (
    <AuthCard title="Set up two-factor authentication" titleId="mfa-setup-title">
      {setup ? (
        <>
          <div className={styles.setup}>
            <p className={styles.setupText}>
              Scan this QR code with Microsoft Authenticator or Google Authenticator.
            </p>
            <QRCodeSVG value={setup.qrCodeUri} size={180} title="QR code for setting up your authenticator app" className={styles.qr} />
            <details>
              <summary className={styles.setupToggle}>Can&apos;t scan the QR code?</summary>
              <div className={styles.manual}>
                <p className={styles.setupText}>
                  Choose <strong>Enter a setup key</strong> in your app and type this key:
                </p>
                <code className={styles.secret}>{setup.secret.match(/.{1,4}/g)?.join(' ')}</code>
                <a className={styles.setupLink} href={setup.qrCodeUri}>
                  On your phone? Open in authenticator app
                </a>
              </div>
            </details>
          </div>

          <p id="mfa-setup-description" className={styles.instructions}>
            Then enter the 6-digit code your app shows to activate two-factor authentication.
          </p>
          <MfaCodeForm submitLabel="Activate 2FA" describedBy="mfa-setup-description" />
        </>
      ) : error ? (
        <Message layout="text">{error}</Message>
      ) : (
        <p className={styles.instructions}>Loading two-factor setup…</p>
      )}

      <AuthLink href="/login">Back to sign in</AuthLink>
    </AuthCard>
  )
}
