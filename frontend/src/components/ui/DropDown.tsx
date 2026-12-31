import { useId, type SelectHTMLAttributes } from 'react'
import Field, { describedBy, type FieldProps } from './Field'
import fieldStyles from './Field.module.css'
import styles from './DropDown.module.css'

type DropDownProps = SelectHTMLAttributes<HTMLSelectElement> & FieldProps & {
  loading?: boolean
}

export default function DropDown({
  id,
  label,
  hint,
  error,
  containerClassName,
  className,
  loading = false,
  disabled,
  children,
  ...props
}: DropDownProps) {
  const generatedId = useId()
  const fieldId = id ?? generatedId

  return (
    <Field id={fieldId} label={label} hint={hint} error={error} containerClassName={containerClassName}>
      <select
        {...props}
        id={fieldId}
        disabled={disabled || loading}
        className={[fieldStyles.control, styles.dropDown, className].filter(Boolean).join(' ')}
        aria-invalid={error ? true : props['aria-invalid']}
        aria-describedby={describedBy(fieldId, { hint, error }, props['aria-describedby'])}
      >
        {children}
      </select>
    </Field>
  )
}
