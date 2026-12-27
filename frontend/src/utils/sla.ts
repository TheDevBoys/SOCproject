import type { AlertSla, SlaClock, SlaStatus, SlaTimer, TicketSla } from '../types/sla'
import { parseApiDate } from './dates'

export const slaStatusLabels: Record<SlaStatus, string> = {
  OnTrack: 'On track',
  AtRisk: 'At risk',
  Breached: 'Breached',
  Paused: 'Paused',
  Met: 'Met',
}

export const slaClockLabels: Record<SlaClock, string> = {
  TwentyFourSeven: '24/7',
  BusinessHours: 'Business hours',
}

export type ActiveTimer = {
  kind: 'Response' | 'Resolution'
  timer: SlaTimer
}

// The timer that matters now: the response timer until someone opens the ticket,
// then the resolution timer.
export function activeTimer(sla: TicketSla | AlertSla): ActiveTimer {
  return !('resolution' in sla) || sla.response.stoppedAt === null
    ? { kind: 'Response', timer: sla.response }
    : { kind: 'Resolution', timer: sla.resolution }
}

export type LiveTimer = {
  status: SlaStatus
  remainingMinutes: number
  // true: counted down in the browser every second.
  ticking: boolean
}

// The current state of a timer.
// On the 24/7 clock the browser counts down to the deadline itself.
// On the business-hours clock it uses the server's value: the browser does not know the
// customer's business hours and holidays. The page refreshes that value every minute.
export function liveTimer(sla: TicketSla | AlertSla, timer: SlaTimer, now: number): LiveTimer {
  if (timer.isRunning && sla.clock === 'TwentyFourSeven' && timer.deadline) {
    const remainingMinutes = (parseApiDate(timer.deadline) - now) / 60_000
    const elapsedMinutes = timer.targetMinutes - remainingMinutes
    const warningAt = (timer.targetMinutes * sla.warningThresholdPercent) / 100

    const status: SlaStatus =
      remainingMinutes <= 0 ? 'Breached' : elapsedMinutes >= warningAt ? 'AtRisk' : 'OnTrack'

    return { status, remainingMinutes, ticking: true }
  }

  return { status: timer.status, remainingMinutes: timer.remainingMinutes, ticking: false }
}

// "00:12:30" (ticking), or "3h 20m" (business hours, paused).
export function formatRemaining(minutes: number, ticking: boolean): string {
  const absolute = Math.abs(minutes)

  if (ticking) {
    const totalSeconds = Math.floor(absolute * 60)
    const hours = Math.floor(totalSeconds / 3600)
    const mins = Math.floor((totalSeconds % 3600) / 60)
    const secs = totalSeconds % 60
    return [hours, mins, secs].map(part => String(part).padStart(2, '0')).join(':')
  }

  const whole = Math.floor(absolute)
  const hours = Math.floor(whole / 60)
  const mins = whole % 60
  return hours > 0 ? `${hours}h ${String(mins).padStart(2, '0')}m` : `${mins}m`
}

// Sort key: the most urgent ticket first. Paused and finished timers go to the bottom.
export function slaSortKey(sla: TicketSla | null, now: number): number {
  if (!sla) return Number.MAX_SAFE_INTEGER
  const { timer } = activeTimer(sla)
  if (timer.stoppedAt !== null) return Number.MAX_SAFE_INTEGER - 1
  const live = liveTimer(sla, timer, now)
  if (!timer.isRunning) return 1_000_000_000 + live.remainingMinutes
  return live.remainingMinutes
}
