import { apiFetch } from './api'
import type { Customer, CustomerInput, CustomerStatus } from '../types/customer'

// All customers the signed-in user may see (the backend filters on customer access).
// Pages that only need id and name can use the result as CustomerSummary[].
export function getCustomers() {
  return apiFetch<Customer[]>('/customers')
}

// A new customer starts as Onboarding; the backend decides the id and the status.
export function createCustomer(input: CustomerInput) {
  return apiFetch<Customer>('/customers', { method: 'POST', body: input })
}

// Saves all fields, including the status. Deactivating = status 'Inactive'.
export function updateCustomer(id: number, input: CustomerInput & { status: CustomerStatus }) {
  return apiFetch<Customer>(`/customers/${id}`, { method: 'PUT', body: input })
}
