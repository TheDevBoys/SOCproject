// Mirrors the DTOs of CaseWorkController: tasks, observables, chat and evidence of a case.
// Times are UTC without a time zone suffix. Read them with parseApiDate.

export type CaseTask = {
  id: number
  title: string
  isDone: boolean
  dueAt: string | null
  createdAt: string
  completedAt: string | null
  completedByName: string | null
  assignedUserId: string | null
  assignedUserName: string | null
  // Role key of the assignee, for example "Tier2".
  assignedUserRole: string | null
}

export const observableTypes = ['Domain', 'IP address', 'Email address', 'URL', 'User', 'Host', 'File hash'] as const
export type ObservableType = (typeof observableTypes)[number]

export const observableVerdicts = ['Malicious', 'Suspicious', 'Affected', 'Clean'] as const
export type ObservableVerdict = (typeof observableVerdicts)[number]

export type Observable = {
  id: number
  type: ObservableType
  value: string
  verdict: ObservableVerdict | 'Unknown'
  context: string
  createdAt: string
  createdByName: string | null
}

export type CaseMessage = {
  id: number
  message: string
  createdAt: string
  // true: only the SOC team sees it. false: the customer sees it too.
  isInternal: boolean
  userId: string
  userName: string
  // Role key of the writer, for example "Tier2" or "Customer".
  userRole: string
}

export type EvidenceFile = {
  id: number
  fileName: string
  contentType: string
  sizeBytes: number
  retentionDays: number
  isSensitive: boolean
  uploadedAt: string
  uploadedByName: string
}
