// One place for calling the backend: sends the session cookie and turns errors into readable messages.
// Use this for new services instead of calling fetch directly.

export class ApiError extends Error {
  constructor(message: string, readonly status: number) {
    super(message)
  }
}

const serverUnavailable = 'The server is not available. Try again in a moment.'

type ApiOptions = {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  body?: unknown
}

export async function apiFetch<T>(path: string, options: ApiOptions = {}): Promise<T> {
  const hasBody = options.body !== undefined
  // FormData (a file upload) is sent as it is: the browser sets the multipart Content-Type itself.
  const isForm = options.body instanceof FormData

  const response = await fetch(`/api${path}`, {
    method: options.method ?? 'GET',
    credentials: 'include',
    cache: 'no-store',
    headers: hasBody && !isForm ? { 'Content-Type': 'application/json' } : undefined,
    body: !hasBody ? undefined : isForm ? (options.body as FormData) : JSON.stringify(options.body),
  }).catch(() => {
    // No response at all, for example without a network connection.
    throw new ApiError(serverUnavailable, 0)
  })

  // The backend answers with JSON, plain text (for example BadRequest("...")) or nothing.
  const text = await response.text()
  const data = text ? parseBody(text) : null

  if (!response.ok) {
    throw new ApiError(errorMessage(response.status, data), response.status)
  }

  return data as T
}

function parseBody(text: string): unknown {
  try {
    return JSON.parse(text)
  } catch {
    return text
  }
}

function errorMessage(status: number, data: unknown): string {
  // Plain text with a 5xx status comes from the proxy when the backend is down ("Internal Server Error").
  if (typeof data === 'string' && status >= 500) {
    return serverUnavailable
  }

  if (typeof data === 'string' && data.trim() !== '') {
    return data
  }

  if (typeof data === 'object' && data !== null) {
    if ('message' in data && typeof data.message === 'string') {
      return data.message
    }

    // ASP.NET validation errors: { errors: { Field: ["message"] } }
    if ('errors' in data && typeof data.errors === 'object' && data.errors !== null) {
      const first = Object.values(data.errors as Record<string, string[]>).flat()[0]
      if (first) return first
    }
  }

  if (status === 401) return 'Your session has expired. Sign in again.'
  if (status === 403) return 'You do not have permission to do this.'
  if (status === 404) return 'This item does not exist or you do not have access to it.'
  return `The request failed (HTTP ${status}). Check the backend logs for the cause.`
}
