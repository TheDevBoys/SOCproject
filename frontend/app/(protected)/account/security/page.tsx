import Button from '../../../../src/components/ui/Button'
import Card from '../../../../src/components/ui/Card'
import ChangePasswordForm from './components/ChangePasswordForm'
import styles from './page.module.css'
import ActiveSessions from './components/ActiveSessions'

export const metadata = {
  title: 'Security | DevBoys',
}

export default function SecurityPage() {
  return (
    <div className={styles.grid}>
      <ChangePasswordForm />
      <div className={styles.column}>
        <Card title="Two-factor authentication" titleId="two-factor-title" badge={<span className={styles.badge}>Active</span>}>
          <dl className={styles.details}>
            <div><dt>Method</dt><dd>Authenticator app</dd></div>
            <div><dt>Set up on</dt><dd>02-09-2026</dd></div>
            <div><dt>Recovery codes</dt><dd>8 of 10 left</dd></div>
          </dl>
          <div className={styles.actions}>
            <Button variant="secondary" type="button" aria-disabled="true">Set up again</Button>
            <Button variant="secondary" type="button" aria-disabled="true">Generate new recovery codes</Button>
          </div>
          <p className={styles.note}>Two-factor authentication cannot be turned off. If you lose your phone, a superuser helps you link a new one.</p>
        </Card>
        <ActiveSessions />
      </div>
    </div>
  )
}
