export type CustomerStatus = 'Onboarding' | 'Active' | 'Inactive'

export type DataIsolation = 'SharedRowLevelSecurity' | 'OwnSchema' | 'OwnDatabase'

export type Customer = {
  id: number
  name: string
  sector: string
  dataIsolation: DataIsolation
  retentionDays: number
  dataResidency: string
  contactName: string
  contactEmail: string
  status: CustomerStatus
  canModify: boolean
}

export type CustomerSummary = {
  id: number
  name: string
}

export type CustomerInput = Omit<Customer, 'id' | 'status' | 'canModify'> //constructs a new object type by taking an existing type and removing specific properties
