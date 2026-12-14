import AuthLayout from '../../src/components/auth/AuthLayout'
import ForgotPasswordForm from './components/ForgotPasswordForm'
import styles from '../../src/components/auth/AuthLayout.module.css'

export const metadata = {
  title: 'Forgot password | DevBoys',
  referrer: 'no-referrer',
}

export default function Page() {
  return (
    <AuthLayout
      title="Reset your password."
      description={
        <p className={styles.description}>
          We send a reset link to your work email address. Your authenticator app stays linked to your account.
        </p>
      }
      footer="For SOC staff only."
    >
      <ForgotPasswordForm />
    </AuthLayout>
  )
}
