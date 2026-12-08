export async function getCustomerAccess(userId: string): Promise<{ id: number, name: string }[]> {
  const response = await fetch(`/api/users/${userId}/customers`, {
    credentials: 'include',
  })

  if (!response.ok) {
    throw new Error('Failed to fetch customer access')
  }

  return response.json()
}

export async function grantAccess(userId: string, customerId: number): Promise<void> {
  const response = await fetch(`/api/users/${userId}/customers`, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ customerId }),
  })

  if (!response.ok) {
    throw new Error('Failed to grant customer access')
  }
}

export async function revokeAccess(userId: string, customerId: number): Promise<void> {
  const response = await fetch(`/api/users/${userId}/customers/${customerId}`, {
    method: 'DELETE',
    credentials: 'include',
  })

  if (!response.ok) {
    throw new Error('Failed to revoke customer access')
  }
}