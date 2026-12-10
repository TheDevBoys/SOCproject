import { apiFetch } from './api'
import type { CustomerSlaSettings, UpdateCustomerSlaSettings } from '../types/sla'

export function getCustomerSla(customerId: number) {
  return apiFetch<CustomerSlaSettings>(`/customers/${customerId}/sla`)
}

// Needs the sla.manage permission. New values apply to new tickets only.
export function updateCustomerSla(customerId: number, settings: UpdateCustomerSlaSettings) {
  return apiFetch<CustomerSlaSettings>(`/customers/${customerId}/sla`, { method: 'PUT', body: settings })
}
