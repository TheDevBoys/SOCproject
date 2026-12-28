import { apiFetch } from './api'
import type { CaseMessage, CaseTask, EvidenceFile, Observable, ObservableType, ObservableVerdict } from '../types/caseWork'

// Tasks, observables, chat and evidence of one case. All routes start with /tickets/{id}.

export function getTasks(ticketId: number) {
  return apiFetch<CaseTask[]>(`/tickets/${ticketId}/tasks`)
}

export function createTask(ticketId: number, title: string) {
  return apiFetch<CaseTask>(`/tickets/${ticketId}/tasks`, { method: 'POST', body: { title } })
}

// isDone true ticks the task off, false opens it again.
export function updateTask(ticketId: number, taskId: number, isDone: boolean) {
  return apiFetch<CaseTask>(`/tickets/${ticketId}/tasks/${taskId}`, { method: 'PATCH', body: { isDone } })
}

export function getObservables(ticketId: number) {
  return apiFetch<Observable[]>(`/tickets/${ticketId}/observables`)
}

export type NewObservable = {
  type: ObservableType
  value: string
  verdict: ObservableVerdict
  context: string
}

export function createObservable(ticketId: number, observable: NewObservable) {
  return apiFetch<Observable>(`/tickets/${ticketId}/observables`, { method: 'POST', body: observable })
}

export function getMessages(ticketId: number) {
  return apiFetch<CaseMessage[]>(`/tickets/${ticketId}/messages`)
}

export function sendMessage(ticketId: number, message: string, isInternal: boolean) {
  return apiFetch<CaseMessage>(`/tickets/${ticketId}/messages`, { method: 'POST', body: { message, isInternal } })
}

export function getEvidence(ticketId: number) {
  return apiFetch<EvidenceFile[]>(`/tickets/${ticketId}/evidence`)
}

// Sends the file as multipart/form-data, the way the backend expects an upload.
export function uploadEvidence(ticketId: number, file: File, retentionDays: 30 | 90, isSensitive: boolean) {
  const form = new FormData()
  form.append('file', file)
  form.append('retentionDays', String(retentionDays))
  form.append('isSensitive', String(isSensitive))
  return apiFetch<EvidenceFile>(`/tickets/${ticketId}/evidence`, { method: 'POST', body: form })
}

// The browser downloads the file from this address. The backend writes the download to the audit log.
export function evidenceDownloadUrl(ticketId: number, fileId: number) {
  return `/api/tickets/${ticketId}/evidence/${fileId}/download`
}
