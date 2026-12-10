'use client'

import { useEffect, useState } from 'react'
import styles from './page.module.css'
import DropDown from '../../../src/components/ui/DropDown'
import Button from '../../../src/components/ui/Button'
import AlertsChart from '../../../src/components/reports/AlertsCharts'
import AlertCaseSummary from '../../../src/components/reports/AlertCaseSummary'
import SLAComplianceTable from '../../../src/components/reports/SLAComplianceTable'
import { getCustomers } from '../../../src/services/customers'
import { getReport } from '../../../src/services/stats'
import type { CustomerSummary } from '../../../src/types/customer'
import type { Report } from '../../../src/types/stats'

const periods = [7, 30, 90]

// "35 min" or "2 h 41 min"; "-" when there is nothing to average.
function formatMinutes(minutes: number | null) {
  if (minutes === null) return '-'
  const whole = Math.round(minutes)
  const hours = Math.floor(whole / 60)
  return hours > 0 ? `${hours} h ${whole % 60} min` : `${whole} min`
}

export default function ReportsPage() {
  const [days, setDays] = useState(30)
  // '' = all customers the user has access to.
  const [customerId, setCustomerId] = useState('')
  const [customers, setCustomers] = useState<CustomerSummary[]>([])
  const [report, setReport] = useState<Report | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    getCustomers()
      .then(setCustomers)
      .catch(err => setError(err instanceof Error ? err.message : 'Could not load customers.'))
  }, [])

  // Reload when the period or the customer filter changes.
  useEffect(() => {
    let cancelled = false
    setLoading(true)
    getReport(days, customerId === '' ? undefined : Number(customerId))
      .then(data => {
        if (!cancelled) {
          setReport(data)
          setError(null)
        }
      })
      .catch(err => {
        if (!cancelled) setError(err instanceof Error ? err.message : 'Could not load the report.')
      })
      .finally(() => {
        if (!cancelled) setLoading(false)
      })
    return () => {
      cancelled = true
    }
  }, [days, customerId])

  const falsePositivePercent = report && report.alertsReceived > 0
    ? Math.round((report.alertsFalsePositive / report.alertsReceived) * 100)
    : null

  const metrics = report
    ? [
        {
          label: 'SLA compliance',
          value: report.slaCompliancePercent === null ? '-' : `${report.slaCompliancePercent}%`,
          detail: `${report.resolvedWithinSla} of ${report.casesResolved} cases within SLA`,
        },
        {
          label: 'Average first response',
          value: formatMinutes(report.avgFirstResponseMinutes),
          detail: `time until a case was opened, last ${report.days} days`,
        },
        {
          label: 'Average time to resolve critical',
          value: formatMinutes(report.avgCriticalResolutionMinutes),
          detail: 'target: within 4 hours',
        },
        {
          label: 'Alerts closed as false positive',
          value: falsePositivePercent === null ? '-' : `${falsePositivePercent}%`,
          detail: `of ${report.alertsReceived.toLocaleString('en-US')} alerts`,
        },
      ]
    : []

  return (
    <main className={styles.main}>
      <div className={styles.reportsHeader}>
        <div>
          <h1>SOC reports</h1>
          <p>How the SOC performs over a longer period. The dashboard shows what is happening now; this page shows the trend.</p>
        </div>
        <DropDown aria-label="Reporting period" value={days} onChange={event => setDays(Number(event.target.value))}>
          {periods.map(period => <option key={period} value={period}>Last {period} days</option>)}
        </DropDown>
      </div>
      <div className={styles.reportsFilter}>
        <DropDown aria-label="Customer filter" value={customerId} onChange={event => setCustomerId(event.target.value)}>
          <option value="">All customers with access ({customers.length})</option>
          {customers.map(customer => <option key={customer.id} value={customer.id}>{customer.name}</option>)}
        </DropDown>
        {/* The browser's print dialog can save the page as a PDF. */}
        <Button variant="secondary" type="button" disabled={!report} onClick={() => window.print()}>Export (PDF)</Button>
      </div>
      {error && <p role="alert" className={styles.error}>{error}</p>}
      {loading && !report && <p className={styles.loading}>Loading report…</p>}
      {report && (
        <>
          <dl className={styles.cardContainer}>
            {metrics.map(metric => (
              <div key={metric.label} className={styles.metric}>
                <dt>{metric.label}</dt>
                <dd>
                  <strong>{metric.value}</strong>
                  <span>{metric.detail}</span>
                </dd>
              </div>
            ))}
          </dl>
          <div className={styles.reportsOverview}>
            <AlertsChart alertsPerDay={report.alertsPerDay} from={report.from} />
            <AlertCaseSummary report={report} />
          </div>
          <div className={styles.reportsTable}>
            <SLAComplianceTable rows={report.perCustomer} />
          </div>
        </>
      )}
    </main>
  )
}
