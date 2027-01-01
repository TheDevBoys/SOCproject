import { maxPasswordLength, minPasswordLength } from '../../utils/passwords'
import TextField from '../ui/TextField'

type NewPasswordFieldsProps = {
  id: string
  label?: string
  confirmationLabel?: string
  password: string
  confirmation: string
  minLength?: number
  onPasswordChange: (value: string) => void
  onConfirmationChange: (value: string) => void
}

export default function NewPasswordFields({
  id,
  label = 'New password',
  confirmationLabel = 'Confirm new password',
  password,
  confirmation,
  minLength,
  onPasswordChange,
  onConfirmationChange,
}: NewPasswordFieldsProps) {
  return (
    <>
      <TextField
        id={id}
        label={label}
        type="password"
        autoComplete="new-password"
        placeholder={`At least ${minPasswordLength} characters`}
        required
        minLength={minLength}
        maxLength={maxPasswordLength}
        value={password}
        onChange={event => onPasswordChange(event.target.value)}
      />
      <TextField
        id={`${id}-confirm`}
        label={confirmationLabel}
        type="password"
        autoComplete="new-password"
        required
        maxLength={maxPasswordLength}
        value={confirmation}
        onChange={event => onConfirmationChange(event.target.value)}
      />
    </>
  )
}
