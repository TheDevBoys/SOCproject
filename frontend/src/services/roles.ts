import type { RoleAccess } from '../types/role'

export async function roleRequest<T>(path = '', method = 'GET', body?: RoleAccess): Promise<T> {
  const response = await fetch(`/api/roles${path}`, {
    method,
    cache: 'no-store',
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  })

  if (!response.ok) {
    const data = await response.json().catch(() => null)
    throw new Error(data?.message ?? `Access settings request failed (${response.status}).`)
  }

  return response.status === 204 || response.status === 201 ? undefined as T : response.json()
}
