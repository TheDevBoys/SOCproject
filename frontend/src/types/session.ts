export type UserSession = {
  id: string
  deviceType: 'Desktop' | 'Mobile' | 'Tablet' | 'Unknown'
  operatingSystem: string
  browser: string
  deviceModel: string | null
  country: string | null
  createdAt: string
  lastActiveAt: string
  isCurrent: boolean
}
