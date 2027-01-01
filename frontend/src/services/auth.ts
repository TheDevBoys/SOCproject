import type { CurrentUser, LoginRequest, LoginResponse, MfaSetup, ChangePasswordRequest } from '../types/auth'

export async function login(request: LoginRequest): Promise<LoginResponse> {
  const response = await fetch('/api/auth/login', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request),
  })

  if (response.ok || response.status === 401) {
    return response.json()
  }

  if (response.status === 400) {
    return { success: false, requiresMfa: false, message: 'Enter a valid email address and password.' }
  }

  throw new Error(`Login failed: ${response.status} ${response.statusText}`)
}
export async function changePassword(request: ChangePasswordRequest): Promise<boolean> {
  const response = await fetch('/api/auth/change-password', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request),
  })

  if (response.ok) {
    return true
  }

  if (response.status === 401 || response.status === 400) {
    return false
  }

  throw new Error(`Change password failed: ${response.status} ${response.statusText}`)
}

export async function getMfaSetup(): Promise<MfaSetup | null> {
  const response = await fetch('/api/auth/mfa/setup', {
    credentials: 'include',
    cache: 'no-store',
  })

  if (response.status === 401) {
    return null
  }

  if (!response.ok) {
    throw new Error(`MFA setup failed: ${response.status} ${response.statusText}`)
  }

  return response.json()
}

export type VerifyMfaResult =
  | { status: 'verified' }
  | { status: 'invalid_code' }
  | { status: 'session_expired' }
  | { status: 'rate_limited'; message: string }

export async function verifyMfa(code: string): Promise<VerifyMfaResult> {
  const response = await fetch('/api/auth/mfa/verify', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ code }),
  })

  if (response.ok) {
    return { status: 'verified' }
  }

  if (response.status === 400) {
    return { status: 'invalid_code' }
  }

  if (response.status === 401) {
    const body = await response.json().catch(() => null)
    if (typeof body?.message === 'string' && body.message.trim().length > 0) {
      return { status: 'invalid_code' }
    }
    return { status: 'session_expired' }
  }

  if (response.status === 429) {
    const fallback = 'Too many attempts. Please try again later.'
    const message = await messageFrom(response, fallback)
    return { status: 'rate_limited', message: message.trim() || fallback }
  }

  throw new Error(`MFA verification failed: ${response.status} ${response.statusText}`)
}

export async function getCurrentUser(): Promise<CurrentUser | null> {
  const response = await fetch('/api/auth/me', {
    credentials: 'include',
    cache: 'no-store',
  })

  if (response.status === 401) {
    return null
  }

  if (!response.ok) {
    throw new Error(`Could not load user: ${response.status} ${response.statusText}`)
  }

  return response.json()
}

export async function logout(): Promise<void> {
  const response = await fetch('/api/auth/logout', {
    method: 'POST',
    credentials: 'include'
  })

  if (!response.ok) {
    throw new Error(`Could not sign out: ${response.status} ${response.statusText}`)
  }
}

export type ResetTokenState = 'Valid' | 'Invalid' | 'Expired'

async function messageFrom(response: Response, fallback: string) {
  try {
    const body = await response.json()
    return typeof body?.message === 'string' ? body.message : fallback
  } catch {
    return fallback
  }
}

export async function requestPasswordReset(email: string): Promise<string> {
  const response = await fetch('/api/auth/forgot-password', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email }),
  })

  if (response.status === 429) {
    throw new Error('Too many requests. Wait a few minutes and try again.')
  }

  if (!response.ok) {
    throw new Error(await messageFrom(response, 'Could not send the request. Please try again later.'))
  }

  return messageFrom(response, 'If an account exists for this email address, you will receive a reset link shortly.')
}

export async function validateResetToken(token: string): Promise<ResetTokenState> {
  const response = await fetch('/api/auth/reset-password/validate', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ token }),
  })

  if (response.status === 429) {
    throw new Error('Too many attempts. Wait a few minutes and try again.')
  }

  if (response.status >= 500) {
    throw new Error('Could not check the reset link. Please try again later.')
  }

  if (!response.ok) {
    return 'Invalid'
  }

  const body = await response.json()
  return body.state === 'Valid' || body.state === 'Expired' ? body.state : 'Invalid'
}

export type ResetPasswordResult =
  | { status: 'completed'; message: string }
  | { status: 'invalid' | 'expired' | 'error'; message: string }

export async function resetPassword(token: string, password: string, confirmPassword: string): Promise<ResetPasswordResult> {
  const response = await fetch('/api/auth/reset-password', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ token, password, confirmPassword }),
  })

  if (response.status === 429) {
    return { status: 'error', message: 'Too many attempts. Wait a few minutes and try again.' }
  }

  const body = await response.json().catch(() => null)
  const message = typeof body?.message === 'string' ? body.message : 'Could not reset your password. Please try again.'

  if (response.ok) return { status: 'completed', message }
  if (body?.state === 'Expired') return { status: 'expired', message }
  if (body?.state === 'Invalid') return { status: 'invalid', message }
  return { status: 'error', message }
}
