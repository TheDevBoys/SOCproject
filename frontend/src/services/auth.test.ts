import { afterEach, describe, expect, it, vi } from 'vitest'
import { changePassword, getCurrentUser, getMfaSetup, login, logout, requestPasswordReset, resetPassword, validateResetToken, verifyMfa } from './auth'

const email = 'alex@example.org'
const password = 'x'.repeat(12)
const credentials = { email, password }
const change = { currentPassword: 'a'.repeat(12), newPassword: password, confirmNewPassword: password }
const token = 'reset+token'
const code = '012345'
const reset = () => resetPassword(token, password, password)
const forgot = () => requestPasswordReset(email)
const validate = () => validateResetToken(token)
const verify = () => verifyMfa(code)
const loginResult = { success: true, requiresMfa: true, message: 'Continue' }
const setup = { setupRequired: true, secret: 'example', qrCodeUri: 'otpauth://totp/example' }
const user = { id: 'u1', email, permissions: ['case.read'] }
const message = 'Check your email.'
const attempts = 'Too many attempts. Wait a few minutes and try again.'

function respond(status: number, data?: unknown) {
  const fetchMock = vi.fn(async (_url: string, _options: RequestInit) =>
    new Response(data === undefined ? null : JSON.stringify(data), { status, statusText: 'Test response' }))
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

afterEach(() => vi.unstubAllGlobals())

describe.each([
  { path: 'login', run: () => login(credentials), body: credentials, data: loginResult, result: loginResult, failure: 'Login failed' },
  { path: 'change-password', run: () => changePassword(change), body: change, result: true, failure: 'Change password failed' },
  { path: 'mfa/setup', run: getMfaSetup, method: 'GET', data: setup, result: setup, failure: 'MFA setup failed' },
  { path: 'mfa/verify', run: verify, body: { code }, result: { status: 'verified' }, failure: 'MFA verification failed' },
  { path: 'me', run: getCurrentUser, method: 'GET', data: user, result: user, failure: 'Could not load user' },
  { path: 'logout', run: logout },
  { path: 'forgot-password', run: forgot, body: { email }, data: { message }, result: message },
  { path: 'reset-password/validate', run: validate, body: { token }, data: { state: 'Valid' }, result: 'Valid' },
  { path: 'reset-password', run: reset, body: { token, password, confirmPassword: password },
    data: { message: 'Changed' }, result: { status: 'completed', message: 'Changed' } },
])('$path', ({ path, run, body, data, result, method = 'POST', failure }) => {
  it('sends the session and returns the successful result', async () => {
    const fetchMock = respond(data ? 200 : 204, data)

    await expect(run()).resolves.toEqual(result)
    const [url, options] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/auth/' + path)
    expect(options.method ?? 'GET').toBe(method)
    expect(options.credentials).toBe('include')
    expect(options.body).toBe(JSON.stringify(body))
    if (body) expect(options.headers).toEqual({ 'Content-Type': 'application/json' })
    if (method === 'GET') expect(options.cache).toBe('no-store')
  })

  it('propagates connection failures', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Offline')))

    await expect(run()).rejects.toThrow('Offline')
  })

  if (failure) {
    it('includes the unexpected HTTP status', async () => {
      respond(503)
      await expect(run()).rejects.toThrow(failure + ': 503 Test response')
    })
  }
})

it('returns the login rejection from the API', async () => {
  const rejected = { success: false, requiresMfa: false, message: 'Invalid email or password' }
  respond(401, rejected)
  await expect(login(credentials)).resolves.toEqual(rejected)
})

it('explains malformed login details', async () => {
  respond(400)
  await expect(login(credentials)).resolves.toEqual({
    success: false, requiresMfa: false, message: 'Enter a valid email address and password.',
  })
})

it.each([400, 401])('declines a password change on HTTP %d', async status => {
  respond(status)
  await expect(changePassword(change)).resolves.toBe(false)
})

it.each([getCurrentUser, getMfaSetup])('%s returns null without a session', async run => {
  respond(401)
  await expect(run()).resolves.toBeNull()
})

it.each([
  [400, undefined, { status: 'invalid_code' }],
  [401, { message: 'Wrong code' }, { status: 'invalid_code' }],
  [401, undefined, { status: 'session_expired' }],
  [401, { message: ' ' }, { status: 'session_expired' }],
  [429, { message: ' Wait ' }, { status: 'rate_limited', message: 'Wait' }],
  [429, { message: ' ' }, { status: 'rate_limited', message: 'Too many attempts. Please try again later.' }],
] as const)('handles MFA HTTP %d with %j', async (status, data, result) => {
  respond(status, data)
  await expect(verify()).resolves.toEqual(result)
})

it('keeps recovery anonymous when the success message is missing', async () => {
  respond(200)
  await expect(forgot()).resolves.toBe('If an account exists for this email address, you will receive a reset link shortly.')
})

it.each([
  [429, undefined, 'Too many requests. Wait a few minutes and try again.'],
  [400, { message: 'Invalid email' }, 'Invalid email'],
  [500, undefined, 'Could not send the request. Please try again later.'],
] as const)('reports recovery HTTP %d', async (status, data, error) => {
  respond(status, data)
  await expect(forgot()).rejects.toThrow(error)
})

it.each([
  [200, 'Expired', 'Expired'],
  [200, 'Invalid', 'Invalid'],
  [200, 'Unknown', 'Invalid'],
  [400, undefined, 'Invalid'],
] as const)('handles token validation HTTP %d with state %s', async (status, state, expected) => {
  respond(status, { state })
  await expect(validate()).resolves.toBe(expected)
})

it('reports throttled token checks', async () => {
  respond(429)
  await expect(validate()).rejects.toThrow(attempts)
})

it.each([
  [400, { state: 'Invalid', message: 'Used' }, { status: 'invalid', message: 'Used' }],
  [400, { state: 'Expired', message: 'Expired' }, { status: 'expired', message: 'Expired' }],
  [400, { message: 'Password reused' }, { status: 'error', message: 'Password reused' }],
  [429, undefined, { status: 'error', message: attempts }],
  [500, undefined, { status: 'error', message: 'Could not reset your password. Please try again.' }],
] as const)('handles reset HTTP %d with %j', async (status, data, result) => {
  respond(status, data)
  await expect(reset()).resolves.toEqual(result)
})

it('reports a failed logout when the server cannot revoke the session', async () => {
  respond(503)
  await expect(logout()).rejects.toThrow()
})

it('distinguishes an unavailable validation service from an invalid token', async () => {
  respond(503)
  await expect(validate()).rejects.toThrow()
})
