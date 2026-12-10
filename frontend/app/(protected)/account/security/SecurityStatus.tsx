'use client'

import { useState } from 'react'
import Button from '../../../../src/components/ui/Button'
import Card from '../../../../src/components/ui/Card'
import { useAuth } from '../../../../src/hooks/useAuth'
import styles from './page.module.css'

// Two-factor status and the current session, from the signed-in user (/api/auth/me).
export default function SecurityStatus() {
  const { user, logout } = useAuth()
  const [signingOut, setSigningOut] = useState(false)

  if (!user) return null

  async function signOut() {
    setSigningOut(true)
    try {
      await logout()
    } finally {
      setSigningOut(false)
    }
  }

  return (
    <div className={styles.column}>
      <Card
        title="Two-factor authentication"
        titleId="two-factor-title"
        badge={<span className={user.mfaEnabled ? styles.badge : styles.inactiveBadge}>{user.mfaEnabled ? 'Active' : 'Not set up'}</span>}
      >
        <dl className={styles.details}>
          <div><dt>Method</dt><dd>{user.mfaEnabled ? 'Authenticator app' : 'None'}</dd></div>
          <div><dt>Account</dt><dd>{user.email}</dd></div>
        </dl>
        <p className={styles.note}>
          {user.mfaEnabled
            ? 'Two-factor authentication cannot be turned off. If you lose your phone, a superuser helps you link a new one.'
            : 'This account signs in without a code. Ask a superuser to turn on two-factor authentication.'}
        </p>
      </Card>
      <Card title="This session" titleId="sessions-title">
        <dl className={styles.details}>
          <div><dt>Signed in as</dt><dd>{user.name}</dd></div>
          <div><dt>Session</dt><dd>This browser, active now</dd></div>
        </dl>
        <div className={styles.actions}>
          <Button variant="secondary" type="button" loading={signingOut} onClick={signOut}>Sign out</Button>
        </div>
        <p className={styles.note}>Signing out ends the session cookie in this browser.</p>
      </Card>
    </div>
  )
}
