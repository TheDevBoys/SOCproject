import ChangePasswordForm from './components/ChangePasswordForm'
import ActiveSessions from './components/ActiveSessions'
import TwoFactorCard from './components/TwoFactorCard'
import styles from './page.module.css'

export const metadata = {
  title: 'Security | DevBoys',
}

export default function SecurityPage() {
  return (
    <div className={styles.grid}>
      <ChangePasswordForm />
      <div className={styles.column}>
        <TwoFactorCard />
        <ActiveSessions />
      </div>
    </div>
  )
}
