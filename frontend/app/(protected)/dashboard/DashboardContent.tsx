'use client'

import { useCallback, useEffect, useState } from 'react'
import DailyAlertsChart from '../../../src/components/dashboard/DailyAlertsCharts'
import CaseTable from '../../../src/components/dashboard/CaseTable'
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

  const [tickets, setTickets] = useState<Ticket[]>([])
  const [alertStats, setAlertStats] = useState<AlertStats | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  // Only asks for what the user may see; the rest stays empty.
  // Tickets and alert figures load separately: if one fails, the other still shows.
  const load = useCallback(async () => {
    const [ticketResult, statsResult] = await Promise.allSettled([
      canReadTickets ? getTickets() : Promise.resolve([]),
      canReadAlerts ? getAlertStats() : Promise.resolve(null),
    ])

    if (ticketResult.status === 'fulfilled') setTickets(ticketResult.value)
    if (statsResult.status === 'fulfilled') setAlertStats(statsResult.value)

    const failed = [ticketResult, statsResult].find(result => result.status === 'rejected')
    setError(failed && failed.status === 'rejected'
      ? (failed.reason instanceof Error ? failed.reason.message : 'Could not load the dashboard.')
      : null)
    setLoading(false)
  }, [canReadTickets, canReadAlerts])

  useEffect(() => {
    void load()
    const id = window.setInterval(() => void load(), refreshMs)
    return () => window.clearInterval(id)
  }, [load])

  const openCases = tickets.filter(ticket => !isFinished(ticket))
  const waiting = openCases.filter(ticket => ticket.status === 'Waiting on customer').length
  const atRisk = openCases.filter(ticket => liveStatus(ticket, now) === 'AtRisk').length
  const breached = openCases.filter(ticket => liveStatus(ticket, now) === 'Breached').length

  // Average time until a case was opened, over cases that got their first response in the last 24 hours.
  const dayAgo = now - 24 * 60 * 60 * 1000
  const responded = tickets.filter(ticket => {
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

  return (
    <main className={`${styles.main} ${styles.dashboardContent}`}>
      <h1 className={styles.title}>Dashboard</h1>
      <p className={styles.description}>What needs attention now, sorted by SLA pressure.</p>

      {error && <p role="alert" className={styles.error}>{error}</p>}

      <div className={styles.dashboardCards}>
        <section className={styles.metricCard}>
          <h2>Open Alerts</h2>
          <strong>{alertStats ? formatNumber(alertStats.openCount) : '-'}</strong>
          <p>{alertStats ? `${formatNumber(alertStats.receivedLastHour)} received in the last hour` : canReadAlerts ? 'Loading…' : 'No access to alerts'}</p>
        </section>

        <section className={styles.metricCard}>
          <h2>Open Cases</h2>
          <strong>{loading ? '-' : openCases.length}</strong>
          <p>{waiting} waiting for the customer</p>
        </section>

        <section className={styles.metricCard}>
          <h2>SLA&apos;s at risk</h2>
          <strong className={styles.riskValue}>{loading ? '-' : atRisk + breached}</strong>
          <p>{breached} already breached</p>
        </section>

        <section className={styles.metricCard}>
          <h2>Average first response</h2>
          <strong>{avgResponse === null ? '-' : `${Math.round(avgResponse)} min`}</strong>
          <p>time until a case was opened; last 24 hours</p>
        </section>
      </div>

      <div className={styles.reportOverview}>
        <CaseTable cases={urgentCases} now={now} loading={loading} />
        <DailyAlertsChart perHour={alertStats?.perHour ?? new Array(24).fill(0)} />
      </div>

      <div className={styles.dashboardCharts}>
        <section className={styles.card} aria-labelledby="open-work-tier">
          <header className={styles.cardHeader}>
            <h3 id="open-work-tier">Open work per tier</h3>
          </header>
          <div className={styles.tierChart}>
            {tiers.map(item => (
              <div key={item.tier} className={styles.tierRow}>
                <div className={styles.tierLabel}><span>Tier {item.tier}</span><strong>{item.count} open</strong></div>
                <div className={styles.progressTrack}><div className={styles.progressFill} style={{ width: `${(item.count / maxTier) * 100}%` }} /></div>
              </div>
            ))}
            <p className={styles.chartNote}>New tickets always start at Tier 1 and move up a level when escalated.</p>
          </div>
        </section>

        <section className={styles.card} aria-labelledby="open-alerts-source">
          <header className={styles.cardHeader}>
            <h3 id="open-alerts-source">Open alerts by source</h3>
          </header>
          <div className={styles.sourceChart}>
            <div
              className={styles.stackedBar}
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
              {sources.length === 0 && <p className={styles.chartNote}>{alertStats ? 'No open alerts.' : 'Loading…'}</p>}
              {sources.map(item => (
                <div key={item.source} className={styles.sourceRow}>
                  <span className={styles.sourceName}><i className={(sourceStyles[item.source] ?? sourceStyles.NDR).dot} />{item.source}</span>
                  <strong>{percent(item.count)}%</strong>
                  <span className={styles.sourceCount}>{formatNumber(item.count)} alerts</span>
                </div>
              ))}
            </div>
          </div>
        </section>
      </div>
    </main>
  )
}
