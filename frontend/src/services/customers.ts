import type { CustomerSummary } from '../types/customer'

export async function getCustomers(): Promise<CustomerSummary[]> {
  const response = await fetch('/api/customers', {
    credentials: 'include',
  })

  if (!response.ok) {
    throw new Error('Failed to fetch customers')
  }

  return response.json()
}
