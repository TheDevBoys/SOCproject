'use client'

import { useCallback, useEffect, useState } from 'react'
import DailyAlertsChart from './components/DailyAlertsCharts'
import CaseTable from './components/CaseTable'
import Card from '../../../src/components/ui/Card'
import Message from '../../../src/components/ui/Message'
import MetricCards, { type Metric } from '../../../src/components/ui/MetricCards'
import Page, { PageHeader } from '../../../src/components/ui/Page'
import ProgressBar from '../../../src/components/ui/ProgressBar'
import { useNow } from '../../../src/hooks/useNow'
import { usePermission } from '../../../src/hooks/usePermission'
import { getAlertStats } from '../../../src/services/stats'
import { getTickets } from '../../../src/services/tickets'
import { isFinished } from '../../../src/utils/cases'
import { parseApiDate, refreshMs } from '../../../src/utils/dates'
import { formatNumber } from '../../../src/utils/numbers'
import { activeTimer, liveTimer, slaSortKey } from '../../../src/utils/sla'
import styles from './page.module.css'
import type { AlertStats } from '../../../src/types/stats'
import type { Ticket } from '../../../src/types/ticket'

// Colours of the known sources; other sources get the NDR colour.
const sourceStyles: Record<string, { bar: string; dot: string }> = {
  SIEM: { bar: styles.siemBar, dot: styles.siemDot },
  EDR: { bar: styles.edrBar, dot: styles.edrDot },
  NDR: { bar: styles.ndrBar, dot: styles.ndrDot },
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

  const metrics: Metric[] = [
    {
      label: 'Open Alerts',
      value: !alertsStatus && alertStats ? formatNumber(alertStats.openCount) : '-',
      detail: !alertsStatus && alertStats ? `${formatNumber(alertStats.receivedLastHour)} received in the last hour` : (alertsStatus ?? 'Unavailable'),
    },
    {
      label: 'Open Cases',
      value: !ticketsStatus && tickets ? openCases.length : '-',
      detail: !ticketsStatus && tickets ? `${waiting} waiting for the customer` : (ticketsStatus ?? 'Unavailable'),
    },
    {
      label: "SLA's at risk",
      value: !ticketsStatus && tickets ? atRisk + breached : '-',
      detail: !ticketsStatus && tickets ? `${breached} already breached` : (ticketsStatus ?? 'Unavailable'),
      tone: 'risk',
    },
    {
      label: 'Average first response',
      value: !ticketsStatus && tickets && avgResponse !== null ? `${Math.round(avgResponse)} min` : '-',
      detail: !ticketsStatus && tickets ? 'time until a case was opened; last 24 hours' : (ticketsStatus ?? 'Unavailable'),
    },
  ]

  return (
    <Page>
      <PageHeader title="Dashboard" description="What needs attention now, sorted by SLA pressure." />

      <Message>{error}</Message>

      <MetricCards metrics={metrics} />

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
        <Card title="Open work per tier" titleId="open-work-tier">
          <div className={styles.tierChart}>
            {!ticketsStatus && tickets ? (
              <>
                {tiers.map(item => (
                  <div key={item.tier} className={styles.tierRow}>
                    <div className={styles.tierLabel}><span>Tier {item.tier}</span><strong>{item.count} open</strong></div>
                    <ProgressBar percent={(item.count / maxTier) * 100} />
                  </div>
                ))}
                <p className={styles.chartNote}>New tickets always start at Tier 1 and move up a level when escalated.</p>
              </>
            ) : (
              <p className={styles.chartNote}>{ticketsStatus ?? 'Unavailable'}</p>
            )}
          </div>
        </Card>

        <Card title="Open alerts by source" titleId="open-alerts-source">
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
        </Card>
      </div>
    </Page>
  )
}
