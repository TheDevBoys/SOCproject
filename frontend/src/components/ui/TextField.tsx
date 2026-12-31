import { useId, type InputHTMLAttributes } from 'react'
import Field, { describedBy, type FieldProps } from './Field'
import styles from './Field.module.css'

type TextFieldProps = InputHTMLAttributes<HTMLInputElement> & FieldProps

export default function TextField({ id, label, hint, error, containerClassName, type = 'text', className, ...props }: TextFieldProps) {
  const generatedId = useId()
  const fieldId = id ?? generatedId

  return (
    <Field id={fieldId} label={label} hint={hint} error={error} containerClassName={containerClassName}>
      <input
        {...props}
        id={fieldId}
        type={type}
        className={[styles.control, className].filter(Boolean).join(' ')}
        aria-invalid={error ? true : props['aria-invalid']}
        aria-describedby={describedBy(fieldId, { hint, error }, props['aria-describedby'])}
      />
    </Field>
  )
}
