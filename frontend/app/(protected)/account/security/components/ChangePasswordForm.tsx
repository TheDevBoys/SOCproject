'use client'

import { useState, type SubmitEvent } from 'react'
import Button from '../../../../../src/components/ui/Button'
import Card from '../../../../../src/components/ui/Card'
import TextField from '../../../../../src/components/ui/TextField'
import { changePassword } from '../../../../../src/services/auth'
import FormError from '../../../../../src/components/auth/FormError'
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
    if (newPassword.length < 12) {
      setError('Your new password must be at least 12 characters long.')
      return
    }
    if (newPassword !== repeatPassword) {
      setError('Passwords do not match.')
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
          <TextField id="new-password" label="New password" type="password" autoComplete="new-password" required value={newPassword} onChange={(e) => setNewPassword(e.target.value)} />
          <TextField id="repeat-password" label="Repeat new password" type="password" autoComplete="new-password" required value={repeatPassword} onChange={(e) => setRepeatPassword(e.target.value)} />
        </div>
        <FormError message={error} />
        {success && <p className={styles.success} role="status">{success}</p>}
        <Button variant="primary" type="submit" className={styles.save} loading={loading}>
          {loading ? 'Saving…' : 'Save password'}
        </Button>
      </form>
    </Card>
  )
}
