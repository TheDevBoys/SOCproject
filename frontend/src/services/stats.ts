import { apiFetch } from './api'
import type { AlertStats } from '../types/stats'

export function getAlertStats() {
  return apiFetch<AlertStats>('/stats/alerts')
}
