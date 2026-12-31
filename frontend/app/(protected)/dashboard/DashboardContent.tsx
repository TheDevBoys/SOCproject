'use client'

import { useCallback, useEffect, useState } from 'react'
import DailyAlertsChart from './components/DailyAlertsCharts'
import CaseTable from './components/CaseTable'
import Card from '../../../src/components/ui/Card'
import { useNow } from '../../../src/hooks/useNow'
import { usePermission } from '../../../src/hooks/usePermission'
import { getAlertStats } from '../../../src/services/stats'
import { getTickets } from '../../../src/services/tickets'
import { parseApiDate } from '../../../src/utils/dates'
import { activeTimer, liveTimer, slaSortKey } from '../../../src/utils/sla'
import styles from './page.module.css'
import type { AlertStats } from '../../../src/types/stats'
import type { Ticket } from '../../../src/types/ticket'

// Figures change all the time, so reload every minute.
const refreshMs = 60_000

// Colours of the known sources; other sources get the NDR colour.
const sourceStyles: Record<string, { bar: string; dot: string }> = {
  SIEM: { bar: styles.siemBar, dot: styles.siemDot },
  EDR: { bar: styles.edrBar, dot: styles.edrDot },
  NDR: { bar: styles.ndrBar, dot: styles.ndrDot },
}

const formatNumber = (value: number) => value.toLocaleString('en-US')

function isFinished(ticket: Ticket) {
  return ticket.status === 'Resolved' || ticket.status === 'Closed'
}

// Live SLA status of the timer that matters now (response or resolution).
function liveStatus(ticket: Ticket, now: number) {
  if (!ticket.sla) return null
  const { timer } = activeTimer(ticket.sla)
  return liveTimer(ticket.sla, timer, now).status
}

export default function DashboardContent() {
  const canReadTickets = usePermission('ticket.read')
  const canReadAlerts = usePermission('alert.read')
  const now = useNow()

  const [tickets, setTickets] = useState<Ticket[] | null>(null)
  const [alertStats, setAlertStats] = useState<AlertStats | null>(null)
  const [ticketsLoading, setTicketsLoading] = useState(canReadTickets)
  const [alertsLoading, setAlertsLoading] = useState(canReadAlerts)
  const [ticketsError, setTicketsError] = useState<string | null>(null)
  const [alertsError, setAlertsError] = useState<string | null>(null)

  // Only asks for what the user may see; the rest stays empty.
  // Tickets and alert figures load separately: if one fails, the other still shows.
  const load = useCallback(async (initial: boolean, isActive: () => boolean) => {
    if (!canReadTickets) {
      setTickets(null)
      setTicketsError(null)
      setTicketsLoading(false)
    } else if (initial) {
      setTicketsLoading(true)
      setTicketsError(null)
    }

    if (!canReadAlerts) {
      setAlertStats(null)
      setAlertsError(null)
      setAlertsLoading(false)
    } else if (initial) {
      setAlertsLoading(true)
      setAlertsError(null)
    }

    const [ticketResult, statsResult] = await Promise.allSettled([
      canReadTickets ? getTickets() : Promise.resolve(null),
      canReadAlerts ? getAlertStats() : Promise.resolve(null),
    ])

    if (!isActive()) return

    if (canReadTickets) {
      if (ticketResult.status === 'fulfilled') {
        setTickets(ticketResult.value)
        setTicketsError(null)
      } else {
        setTickets(null)
        setTicketsError(ticketResult.reason instanceof Error ? ticketResult.reason.message : 'Could not load the dashboard.')
      }
      setTicketsLoading(false)
    }

    if (canReadAlerts) {
      if (statsResult.status === 'fulfilled') {
        setAlertStats(statsResult.value)
        setAlertsError(null)
      } else {
        setAlertStats(null)
        setAlertsError(statsResult.reason instanceof Error ? statsResult.reason.message : 'Could not load the dashboard.')
      }
      setAlertsLoading(false)
    }
  }, [canReadTickets, canReadAlerts])

  useEffect(() => {
    let active = true
    const isActive = () => active
    void load(true, isActive)
    const id = window.setInterval(() => void load(false, isActive), refreshMs)
    return () => {
      active = false
      window.clearInterval(id)
    }
  }, [load])

  const loadedTickets = tickets ?? []
  const openCases = loadedTickets.filter(ticket => !isFinished(ticket))
  const waiting = openCases.filter(ticket => ticket.status === 'Waiting on customer').length
  const atRisk = openCases.filter(ticket => liveStatus(ticket, now) === 'AtRisk').length
  const breached = openCases.filter(ticket => liveStatus(ticket, now) === 'Breached').length

  // Average time until a case was opened, over cases that got their first response in the last 24 hours.
  const dayAgo = now - 24 * 60 * 60 * 1000
  const responded = loadedTickets.filter(ticket => {
    const stoppedAt = ticket.sla?.response.stoppedAt
    return stoppedAt != null && parseApiDate(stoppedAt) >= dayAgo
  })
  const avgResponse = responded.length === 0
    ? null
    : responded.reduce((sum, ticket) => sum + (ticket.sla?.response.elapsedMinutes ?? 0), 0) / responded.length

  // The six open cases with the least SLA time left.
  const urgentCases = [...openCases]
    .sort((a, b) => slaSortKey(a.sla, now) - slaSortKey(b.sla, now))
    .slice(0, 6)

  const tiers = [1, 2, 3].map(tier => ({ tier, count: openCases.filter(ticket => ticket.tier === tier).length }))
  const maxTier = Math.max(1, ...tiers.map(item => item.count))

  const sources = alertStats?.openBySource ?? []
  const sourceTotal = sources.reduce((sum, item) => sum + item.count, 0)
  const percent = (count: number) => (sourceTotal === 0 ? 0 : Math.round((count / sourceTotal) * 100))

  const error = ticketsError ?? alertsError
  const alertsStatus = !canReadAlerts
    ? 'No access to alerts'
    : alertsLoading
      ? 'Loading…'
      : alertsError || !alertStats
        ? 'Unavailable'
        : null
  const ticketsStatus = !canReadTickets
    ? 'No access to cases'
    : ticketsLoading
      ? 'Loading…'
      : ticketsError || !tickets
        ? 'Unavailable'
        : null

  return (
    <main className={`${styles.main} ${styles.dashboardContent}`}>
      <h1 className={styles.title}>Dashboard</h1>
      <p className={styles.description}>What needs attention now, sorted by SLA pressure.</p>

      {error && <p role="alert" className={styles.error}>{error}</p>}

      <div className={styles.dashboardCards}>
        <section className={styles.metricCard}>
          <h2>Open Alerts</h2>
          <strong>{!alertsStatus && alertStats ? formatNumber(alertStats.openCount) : '-'}</strong>
          <p>{!alertsStatus && alertStats ? `${formatNumber(alertStats.receivedLastHour)} received in the last hour` : (alertsStatus ?? 'Unavailable')}</p>
        </section>

        <section className={styles.metricCard}>
          <h2>Open Cases</h2>
          <strong>{!ticketsStatus && tickets ? openCases.length : '-'}</strong>
          <p>{!ticketsStatus && tickets ? `${waiting} waiting for the customer` : (ticketsStatus ?? 'Unavailable')}</p>
        </section>

        <section className={styles.metricCard}>
          <h2>SLA&apos;s at risk</h2>
          <strong className={styles.riskValue}>{!ticketsStatus && tickets ? atRisk + breached : '-'}</strong>
          <p>{!ticketsStatus && tickets ? `${breached} already breached` : (ticketsStatus ?? 'Unavailable')}</p>
        </section>

        <section className={styles.metricCard}>
          <h2>Average first response</h2>
          <strong>{!ticketsStatus && tickets && avgResponse !== null ? `${Math.round(avgResponse)} min` : '-'}</strong>
          <p>{!ticketsStatus && tickets ? 'time until a case was opened; last 24 hours' : (ticketsStatus ?? 'Unavailable')}</p>
        </section>
      </div>

      <div className={styles.reportOverview}>
        {!ticketsStatus && tickets ? (
          <CaseTable cases={urgentCases} now={now} loading={false} />
        ) : (
          <Card title="Cases at SLA risk" titleId="cases-at-sla-risk" subtitle="by remaining time">
            <p className={styles.chartNote}>{ticketsStatus ?? 'Unavailable'}</p>
          </Card>
        )}
        {!alertsStatus && alertStats ? (
          <DailyAlertsChart perHour={alertStats.perHour} />
        ) : (
          <Card title="Incoming Alerts, Last 24 Hours" titleId="alerts-per-day">
            <p className={styles.chartNote}>{alertsStatus ?? 'Unavailable'}</p>
          </Card>
        )}
      </div>

      <div className={styles.dashboardCharts}>
        <section className={styles.card} aria-labelledby="open-work-tier">
          <header className={styles.cardHeader}>
            <h3 id="open-work-tier">Open work per tier</h3>
          </header>
          <div className={styles.tierChart}>
            {!ticketsStatus && tickets ? (
              <>
                {tiers.map(item => (
                  <div key={item.tier} className={styles.tierRow}>
                    <div className={styles.tierLabel}><span>Tier {item.tier}</span><strong>{item.count} open</strong></div>
                    <div className={styles.progressTrack}><div className={styles.progressFill} style={{ width: `${(item.count / maxTier) * 100}%` }} /></div>
                  </div>
                ))}
                <p className={styles.chartNote}>New tickets always start at Tier 1 and move up a level when escalated.</p>
              </>
            ) : (
              <p className={styles.chartNote}>{ticketsStatus ?? 'Unavailable'}</p>
            )}
          </div>
        </section>

        <section className={styles.card} aria-labelledby="open-alerts-source">
          <header className={styles.cardHeader}>
            <h3 id="open-alerts-source">Open alerts by source</h3>
          </header>
          <div className={styles.sourceChart}>
            {!alertsStatus && alertStats ? (
              <>
                <div
                  className={styles.stackedBar}
                  role="img"
                  aria-label={`Open alerts: ${sources.map(item => `${item.source} ${percent(item.count)} percent`).join(', ') || 'none'}`}
                >
                  {sources.map(item => (
                    <span
                      key={item.source}
                      className={(sourceStyles[item.source] ?? sourceStyles.NDR).bar}
                      style={{ width: `${percent(item.count)}%` }}
                    />
                  ))}
                </div>
                <div className={styles.sourceLegend}>
                  {sources.length === 0 && <p className={styles.chartNote}>No open alerts.</p>}
                  {sources.map(item => (
                    <div key={item.source} className={styles.sourceRow}>
                      <span className={styles.sourceName}><i className={(sourceStyles[item.source] ?? sourceStyles.NDR).dot} />{item.source}</span>
                      <strong>{percent(item.count)}%</strong>
                      <span className={styles.sourceCount}>{formatNumber(item.count)} alerts</span>
                    </div>
                  ))}
                </div>
              </>
            ) : (
              <p className={styles.chartNote}>{alertsStatus ?? 'Unavailable'}</p>
            )}
          </div>
        </section>
      </div>
    </main>
  )
}
