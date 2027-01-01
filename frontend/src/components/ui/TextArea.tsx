import { useId, type TextareaHTMLAttributes } from 'react'
import Field, { describedBy, type FieldProps } from './Field'
import styles from './Field.module.css'

type TextAreaProps = TextareaHTMLAttributes<HTMLTextAreaElement> & FieldProps

export default function TextArea({ id, label, hint, error, containerClassName, className, ...props }: TextAreaProps) {
  const generatedId = useId()
  const fieldId = id ?? generatedId

  return (
    <Field id={fieldId} label={label} hint={hint} error={error} containerClassName={containerClassName}>
      <textarea
        {...props}
        id={fieldId}
        className={[styles.control, className].filter(Boolean).join(' ')}
        aria-invalid={error ? true : props['aria-invalid']}
        aria-describedby={describedBy(fieldId, { hint, error }, props['aria-describedby'])}
      />
    </Field>
  )
}
