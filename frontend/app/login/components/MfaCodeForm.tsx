'use client'

import { useEffect, useRef, useState, type SubmitEvent } from 'react'
import { useRouter } from 'next/navigation'
import styles from '../../../src/components/auth/AuthForm.module.css'
import Button from '../../../src/components/ui/Button'
import Message from '../../../src/components/ui/Message'
import { verifyMfa } from '../../../src/services/auth'
import CodeInput, { CODE_LENGTH, emptyCode } from './CodeInput'

type MfaCodeFormProps = {
  submitLabel: string
  describedBy: string
  focusOnOpen?: boolean
}

export default function MfaCodeForm({ submitLabel, describedBy, focusOnOpen = false }: MfaCodeFormProps) {
  const router = useRouter()
  const inputs = useRef<(HTMLInputElement | null)[]>([])
  const [digits, setDigits] = useState<string[]>(emptyCode)
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)

  useEffect(() => {
    if (focusOnOpen) inputs.current[0]?.focus()
  }, [focusOnOpen])

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    const code = digits.join('')

    if (code.length !== CODE_LENGTH) {
      setError('Enter all 6 digits.')
      return
    }

    setError('')
    setLoading(true)

    try {
      const result = await verifyMfa(code)

      if (result.status === 'verified') {
        router.replace('/dashboard')
        return
      }

      if (result.status === 'session_expired') {
        router.replace('/login')
        return
      }

      if (result.status === 'rate_limited') {
        setError(result.message)
        return
      }

      setError('Invalid or expired code. Try the newest code in your app.')
      setDigits(emptyCode())
      inputs.current[0]?.focus()
    } catch {
      setError('Could not reach the server. Please try again later.')
    } finally {
      setLoading(false)
    }
  }

  return (
    <form onSubmit={handleSubmit}>
      <CodeInput
        digits={digits}
        onChange={next => { setDigits(next); setError('') }}
        inputsRef={inputs}
        describedBy={describedBy}
      />
      <Message layout="text">{error}</Message>
      <Button type="submit" className={styles.submit} loading={loading}>
        {loading ? 'Verifying…' : submitLabel}
      </Button>
    </form>
  )
}
