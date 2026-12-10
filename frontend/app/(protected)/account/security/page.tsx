import ChangePasswordForm from '../../../../src/components/auth/ChangePasswordForm'
import SecurityStatus from './SecurityStatus'
import styles from './page.module.css'

export const metadata = {
  title: 'Security | DevBoys',
}

export default function SecurityPage() {
  return (
    <div className={styles.grid}>
      <ChangePasswordForm />
      <SecurityStatus />
    </div>
  )
}
