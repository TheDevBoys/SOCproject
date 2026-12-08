// One place for calling the backend: sends the session cookie and turns errors into readable messages.
// Use this for new services instead of calling fetch directly.

export class ApiError extends Error {
  constructor(message: string, readonly status: number) {
    super(message)
  }
}

type ApiOptions = {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  body?: unknown
}

export async function apiFetch<T>(path: string, options: ApiOptions = {}): Promise<T> {
  const hasBody = options.body !== undefined

  const response = await fetch(`/api${path}`, {
    method: options.method ?? 'GET',
    credentials: 'include',
    cache: 'no-store',
    headers: hasBody ? { 'Content-Type': 'application/json' } : undefined,
    body: hasBody ? JSON.stringify(options.body) : undefined,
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
