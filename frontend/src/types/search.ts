import type { AlertSeverity } from './alert'
import type { Severity } from './ticket'

export type SearchAlert = {
  id: number
  title: string
  severity: AlertSeverity
  status: string
  sourceDetail: string
  customerName: string
  timestamp: string
}

export type SearchCase = {
  id: number
  title: string
  severity: Severity
  status: string
  customerName: string
  createdAt: string
}

export type SearchObservable = {
  id: number
  type: string
  value: string
  verdict: string
  ticketId: number
  ticketTitle: string
  customerName: string
}

export type SearchResult = {
  query: string
  alerts: SearchAlert[]
  cases: SearchCase[]
  observables: SearchObservable[]
}
