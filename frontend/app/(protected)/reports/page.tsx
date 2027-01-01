'use client'

import { useEffect, useState } from 'react'
import styles from './page.module.css'
import Card from '../../../src/components/ui/Card'
import DropDown from '../../../src/components/ui/DropDown'
import EmptyText from '../../../src/components/ui/EmptyText'
import Message from '../../../src/components/ui/Message'
import Page, { PageHeader } from '../../../src/components/ui/Page'
import Button from '../../../src/components/ui/Button'
import { usePermission } from '../../../src/hooks/usePermission'
import { getReport, recordReportExport } from '../../../src/services/reports'
import type { Report, ReportCustomer, ReportPeriod } from '../../../src/types/reports'
import ReportFilters from './components/ReportFilters'
import ReportMetrics from './components/ReportMetrics'
import ReportSkeleton from './components/ReportSkeleton'
import ReportBreakdown from './components/ReportBreakdown'
import AlertsChart from './components/AlertsChart'
import AlertCaseSummary from './components/AlertCaseSummary'
import CustomerActivityTable from './components/CustomerActivityTable'
import SLAComplianceTable from './components/SLAComplianceTable'
import { formatDateTime, formatPeriodRange } from './format'

const periods: { value: ReportPeriod; label: string }[] = [
  { value: 7, label: 'Last 7 days' },
  { value: 30, label: 'Last 30 days' },
  { value: 90, label: 'Last 90 days' },
]

const sourceLimit = 8

export default function ReportsPage() {
  const canReadReports = usePermission('report.read')
  const [period, setPeriod] = useState<ReportPeriod>(30)
  const [customerId, setCustomerId] = useState<number | null>(null)
  const [customers, setCustomers] = useState<ReportCustomer[]>([])
  const [report, setReport] = useState<Report | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    if (!canReadReports) return

    const controller = new AbortController()
    setLoading(true)
    setError(null)

    getReport({ period, customerId }, controller.signal)
      .then(data => {
        if (controller.signal.aborted) return
        setReport(data)
        setCustomers(data.customers)
      })
      .catch((requestError: unknown) => {
        if (controller.signal.aborted) return
        setReport(null)
        setError(requestError instanceof Error ? requestError.message : 'Could not load the report. Try again in a moment.')
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })

    return () => controller.abort()
  }, [canReadReports, period, customerId, attempt])

  const selectedCustomer = customers.find(customer => customer.id === report?.customerId)

  return (
    <Page className={styles.page}>
      <PageHeader title="SOC reports" description="How the SOC performs over a longer period. The dashboard shows what is happening now; this page shows the trend.">
        {canReadReports && (
          <DropDown
            aria-label="Reporting period"
            className={styles.noPrint}
            value={String(period)}
            onChange={event => setPeriod(Number(event.target.value) as ReportPeriod)}
          >
            {periods.map(option => (
              <option key={option.value} value={option.value}>{option.label}</option>
            ))}
          </DropDown>
        )}
      </PageHeader>

      {!canReadReports ? (
        <Message>You do not have permission to view reports.</Message>
      ) : (
        <>
          <ReportFilters
            customers={customers}
            customerId={customerId}
            onCustomerChange={setCustomerId}
            onExport={() => {
              void recordReportExport({ period, customerId }).catch(() => undefined)
              window.print()
            }}
            exportDisabled={loading || !report}
          />

          {loading ? (
            <ReportSkeleton />
          ) : error || !report ? (
            <Message>
              <div className={styles.loadError}>
                {error ?? 'Could not load the report. Try again in a moment.'}
                <Button variant="secondary" type="button" onClick={() => setAttempt(value => value + 1)}>Try again</Button>
              </div>
            </Message>
          ) : report.customers.length === 0 ? (
            <Card label="Report"><EmptyText>You do not have access to any customers yet, so there is no report data to show.</EmptyText></Card>
          ) : (
            <>
              <p className={styles.periodSummary}>
                <strong>{selectedCustomer ? selectedCustomer.name : `All authorized customers (${report.customers.length})`}</strong>
                <span>Reporting period: {formatPeriodRange(report.from, report.to)}</span>
                <span>Generated {formatDateTime(report.generatedAt)}</span>
              </p>

              <ReportMetrics report={report} />

              <div className={styles.reportsOverview}>
                <AlertsChart perDay={report.alerts.perDay} period={report.period} />
                <AlertCaseSummary alerts={report.alerts} cases={report.cases} />
              </div>

              <div className={styles.breakdowns}>
                <ReportBreakdown
                  title="Alerts per severity"
                  titleId="alerts-per-severity"
                  items={report.alerts.perSeverity.map(item => ({ key: item.severity, label: item.severity, count: item.count }))}
                  emptyText="No alerts were received in this period."
                />
                <ReportBreakdown
                  title="Alerts per source"
                  titleId="alerts-per-source"
                  subtitle="most alerts first"
                  items={report.alerts.perSource.map(item => ({ key: item.source, label: item.source || 'Unknown source', count: item.count }))}
                  emptyText="No alerts were received in this period."
                  limit={sourceLimit}
                />
                <ReportBreakdown
                  title="Cases per severity"
                  titleId="cases-per-severity"
                  subtitle="cases created in this period"
                  items={report.cases.perSeverity.map(item => ({ key: item.severity, label: item.severity, count: item.count }))}
                  emptyText="No cases were created in this period."
                />
                <ReportBreakdown
                  title="Cases per tier"
                  titleId="cases-per-tier"
                  subtitle="current tier of cases created in this period"
                  items={report.cases.perTier.map(item => ({ key: String(item.tier), label: `Tier ${item.tier}`, count: item.count }))}
                  emptyText="No cases were created in this period."
                />
              </div>

              {report.customerId === null && (
                <CustomerActivityTable
                  customers={report.customers}
                  alertsPerCustomer={report.alerts.perCustomer}
                  casesPerCustomer={report.cases.perCustomer}
                />
              )}

              <SLAComplianceTable sla={report.sla} />
            </>
          )}
        </>
      )}
    </Page>
  )
}
