'use client'

import Badge from '../../../../../src/components/ui/Badge'
import Card from '../../../../../src/components/ui/Card'
import { useAuth } from '../../../../../src/hooks/useAuth'
import styles from '../page.module.css'

// Two-factor status of the signed-in user, from /api/auth/me.
export default function TwoFactorCard() {
  const { user } = useAuth()

  if (!user) return null

  return (
    <Card
      title="Two-factor authentication"
      titleId="two-factor-title"
      badge={<Badge tone={user.mfaEnabled ? 'green' : 'yellow'}>{user.mfaEnabled ? 'Active' : 'Not set up'}</Badge>}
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
  )
}
