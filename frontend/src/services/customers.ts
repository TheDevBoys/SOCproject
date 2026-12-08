import { apiFetch } from './api'

// What the backend has for a customer today (DTOs/CustomerDto.cs).
export type CustomerSummary = {
  id: number
  name: string
}

export function getCustomers() {
  return apiFetch<CustomerSummary[]>('/customers')
}
