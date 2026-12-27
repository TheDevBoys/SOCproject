import { describe, expect, it } from 'vitest'
import type { AlertSla, SlaTimer, TicketSla } from '../types/sla'
import { activeTimer, formatRemaining, liveTimer, slaSortKey } from './sla'

const now = Date.parse('2026-12-16T12:00:00Z')

function timer(changes: Partial<SlaTimer> = {}): SlaTimer {
  return {
    targetMinutes: 60, elapsedMinutes: 0, remainingMinutes: 60, deadline: '2026-12-16T13:00:00', status: 'OnTrack',
    isRunning: true, stoppedAt: null, ...changes,
  }
}

function sla(changes: Partial<TicketSla> = {}): TicketSla {
  return {
    priority: 'High', clock: 'TwentyFourSeven', warningThresholdPercent: 75, status: 'OnTrack',
    response: timer(), resolution: timer(), ...changes,
  }
}

describe('activeTimer', () => {
  it('shows the response time until the case is opened, then the resolution time', () => {
    expect(activeTimer(sla()).kind).toBe('Response')
    expect(activeTimer(sla({ response: timer({ stoppedAt: '2026-12-16T11:00:00' }) })).kind).toBe('Resolution')
  })

  it('keeps showing the response time of a closed alert', () => {
    const response = timer({ status: 'Met', isRunning: false, stoppedAt: '2026-12-16T11:00:00' })
    const alertSla: AlertSla = { priority: 'High', clock: 'TwentyFourSeven', warningThresholdPercent: 75, response }
    expect(activeTimer(alertSla)).toEqual({ kind: 'Response', timer: response })
  })
})

describe('liveTimer', () => {
  it.each([
    ['2026-12-16T13:00:00', 'OnTrack'],
    ['2026-12-16T12:15:00', 'AtRisk'],
    ['2026-12-16T12:00:00', 'Breached'],
    ['2026-12-16T11:00:00', 'Breached'],
  ])('counts down to deadline %s: %s', (deadline, status) => {
    expect(liveTimer(sla(), timer({ deadline }), now)).toMatchObject({ status, ticking: true })
  })

  it('uses the value of the server during business hours', () => {
    const server = timer({ status: 'AtRisk', remainingMinutes: 12 })

    expect(liveTimer(sla({ clock: 'BusinessHours' }), server, now)).toEqual({ status: 'AtRisk', remainingMinutes: 12, ticking: false })
  })
})

describe('formatRemaining', () => {
  it.each([
    [12.5, true, '00:12:30'],
    [-61, true, '01:01:00'],
    [200, false, '3h 20m'],
    [45, false, '45m'],
  ])('formats %d minutes (ticking: %s) as %s', (minutes, ticking, text) => {
    expect(formatRemaining(minutes, ticking)).toBe(text)
  })
})

describe('slaSortKey', () => {
  it('puts the most urgent case first and paused or finished cases last', () => {
    const cases = {
      none: null,
      finished: sla({ response: timer({ stoppedAt: '2026-12-16T11:00:00' }), resolution: timer({ stoppedAt: '2026-12-16T11:30:00' }) }),
      paused: sla({ response: timer({ isRunning: false, status: 'Paused' }) }),
      onTrack: sla(),
      breached: sla({ response: timer({ deadline: '2026-12-16T11:00:00' }) }),
    }

    const order = Object.entries(cases).sort(([, a], [, b]) => slaSortKey(a, now) - slaSortKey(b, now)).map(([name]) => name)

    expect(order).toEqual(['breached', 'onTrack', 'paused', 'finished', 'none'])
  })
})
