'use client'

import { useState, type SubmitEvent } from 'react'
import Button from '../../../../../src/components/ui/Button'
import Card from '../../../../../src/components/ui/Card'
import Message from '../../../../../src/components/ui/Message'
import TextField from '../../../../../src/components/ui/TextField'
import { changePassword } from '../../../../../src/services/auth'
import NewPasswordFields from '../../../../../src/components/auth/NewPasswordFields'
import { newPasswordError } from '../../../../../src/utils/passwords'
import styles from './ChangePasswordForm.module.css'

export default function ChangePasswordForm() {
  const [currentPassword, setCurrentPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [repeatPassword, setRepeatPassword] = useState('')
  const [error, setError] = useState('')
  const [success, setSuccess] = useState('')
  const [loading, setLoading] = useState(false)

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    setError('')
    setSuccess('')
    const passwordError = newPasswordError(newPassword, repeatPassword)
    if (passwordError) {
      setError(passwordError)
      return
    }
    if (newPassword === currentPassword) {
      setError('Your new password must be different from your current password.')
      return
    }
    setLoading(true)
    try {
      const result = await changePassword({
        currentPassword: currentPassword,
        newPassword: newPassword,
        confirmNewPassword: repeatPassword,
      })
      if (!result) {
        setError('Unable to change password. Check your current password and try again.')
        return
      }
      setSuccess('Password changed. Your other sessions have been signed out.')
      setCurrentPassword('')
      setNewPassword('')
      setRepeatPassword('')
    } catch {
      setError('Something went wrong.')
    } finally {
      setLoading(false)
    }
  }

  return (
    <Card title="Change password" titleId="password-title">
      <form onSubmit={handleSubmit}>
        <div className={styles.passwordFields}>
          <TextField id="current-password" label="Current password" type="password" autoComplete="current-password" required value={currentPassword} onChange={(e) => setCurrentPassword(e.target.value)} />
          <NewPasswordFields
            id="new-password"
            confirmationLabel="Repeat new password"
            password={newPassword}
            confirmation={repeatPassword}
            onPasswordChange={setNewPassword}
            onConfirmationChange={setRepeatPassword}
          />
        </div>
        <Message layout="text">{error}</Message>
        <Message tone="success" layout="text">{success}</Message>
        <Button variant="primary" type="submit" className={styles.save} loading={loading}>
          {loading ? 'Saving…' : 'Save password'}
        </Button>
      </form>
    </Card>
  )
}
