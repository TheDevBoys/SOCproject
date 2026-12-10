// Mirrors DTOs/AlertStatsDto.cs.

export type AlertStats = {
  openCount: number
  receivedLastHour: number
  // 24 numbers: the oldest hour first, the current hour last.
  perHour: number[]
  openBySource: { source: string; count: number }[]
}
