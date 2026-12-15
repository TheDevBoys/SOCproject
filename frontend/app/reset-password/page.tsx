import AuthLayout from '../../src/components/auth/AuthLayout'
import ResetPasswordForm from './components/ResetPasswordForm'
import styles from '../../src/components/auth/AuthLayout.module.css'

export const metadata = {
  title: 'Choose a new password | DevBoys',
  referrer: 'no-referrer',
}

export default function Page() {
  return (
    <AuthLayout
      title="Choose a new password."
      description={
        <p className={styles.description}>
          All active sessions are signed out after the reset. You then sign in with your new password and authenticator app.
        </p>
      }
      footer="For SOC staff only."
    >
      <ResetPasswordForm />
    </AuthLayout>
  )
}
