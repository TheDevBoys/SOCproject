'use client'

import { useCallback, useEffect, useState, type FormEvent } from 'react'
import Badge, { type BadgeTone } from '../../../src/components/ui/Badge'
import Button from '../../../src/components/ui/Button'
import Card from '../../../src/components/ui/Card'
import CaseLink from '../../../src/components/ui/CaseLink'
import DetailList from '../../../src/components/ui/DetailList'
import EmptyText from '../../../src/components/ui/EmptyText'
import Message from '../../../src/components/ui/Message'
import Page, { PageHeader } from '../../../src/components/ui/Page'
import ProgressBar from '../../../src/components/ui/ProgressBar'
import Table from '../../../src/components/ui/Table'
import textStyles from '../../../src/components/ui/Text.module.css'
import TextField from '../../../src/components/ui/TextField'
import TextLink from '../../../src/components/ui/TextLink'
import { usePermission } from '../../../src/hooks/usePermission'
import { getCustomers } from '../../../src/services/customers'
import {
  getLegalHolds,
  getRetentionPolicies,
  getRetentionStatus,
  liftLegalHold,
  runRetentionDryRun,
  setLegalHold,
} from '../../../src/services/retention'
import { caseReference } from '../../../src/utils/cases'
import { formatFullDateTime, parseApiDate } from '../../../src/utils/dates'
import { formatNumber } from '../../../src/utils/numbers'
import styles from './page.module.css'
import type { Customer } from '../../../src/types/customer'
import type { ExpiryAction, LegalHold, RetentionDryRun, RetentionPolicy, RetentionStatus } from '../../../src/types/retention'

// The default retention period of a customer. Other values are shown as an override.
const defaultCustomerDays = 90

const expiryLabels: Record<ExpiryAction, string> = {
  Delete: 'Deleted',
  DeleteWithCase: 'Deleted with the case',
  Archive: 'Archived',
  Keep: 'Never deleted',
}

function formatDate(value: string) {
  return new Date(parseApiDate(value)).toLocaleDateString('en-GB', { day: '2-digit', month: '2-digit', year: 'numeric' })
}

// "30 days" or the note, for example "Follows the case".
function retentionText(policy: RetentionPolicy) {
  return policy.retentionPeriodInDays !== null ? `${policy.retentionPeriodInDays} days` : policy.retentionNote ?? '-'
}

// Colour of the retention pill: short (30 days), long (90 days), mixed (a choice) or neutral.
function retentionTone(policy: RetentionPolicy): BadgeTone {
  if (policy.retentionPeriodInDays !== null) {
    return policy.retentionPeriodInDays <= 30 ? 'blue' : 'purple'
  }
  return policy.retentionNote?.includes(' or ') ? 'outline' : 'gray'
}

export default function RetentionPolicyPage() {
  const hasManagePermission = usePermission('retention.manage')
  const canUpdateCustomers = usePermission('customer.update')

  const [policies, setPolicies] = useState<RetentionPolicy[]>([])
  const [holds, setHolds] = useState<LegalHold[]>([])
  const [customers, setCustomers] = useState<Customer[]>([])
  const [dryRun, setDryRun] = useState<RetentionDryRun | null>(null)
  const [status, setStatus] = useState<RetentionStatus | null>(null)
  const [loading, setLoading] = useState(true)
  const [running, setRunning] = useState(false)
  const [error, setError] = useState<string | null>(null)

  // Form for a new legal hold.
  const [holdCase, setHoldCase] = useState('')
  const [holdReason, setHoldReason] = useState('')
  const [savingHold, setSavingHold] = useState(false)
  const [liftingId, setLiftingId] = useState<number | null>(null)

  const load = useCallback(async () => {
    try {
      const [policyData, holdData, customerData, statusData] = await Promise.all([
        getRetentionPolicies(),
        getLegalHolds(),
        getCustomers(),
        getRetentionStatus(),
      ])
      setPolicies(policyData)
      setStatus(statusData)
      setHolds(holdData)
      setCustomers(customerData)
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load the retention policy.')
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    void load()
  }, [load])

  async function startDryRun() {
    setRunning(true)
    setError(null)
    try {
      setDryRun(await runRetentionDryRun())
    } catch (err) {
      setError(err instanceof Error ? err.message : 'The dry run failed.')
    } finally {
      setRunning(false)
    }
  }

  async function addHold(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    // Accepts "12", "0012" and "CASE-0012".
    const ticketId = Number(holdCase.trim().replace(/^case-/i, ''))
    if (!Number.isInteger(ticketId) || ticketId <= 0) {
      setError('Enter a case number, for example CASE-0012.')
      return
    }
    if (holdReason.trim() === '') {
      setError('Enter a reason for the legal hold.')
      return
    }

    setSavingHold(true)
    setError(null)
    try {
      await setLegalHold(ticketId, holdReason.trim())
      setHoldCase('')
      setHoldReason('')
      setHolds(await getLegalHolds())
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not set the legal hold.')
    } finally {
      setSavingHold(false)
    }
  }

  async function removeHold(hold: LegalHold) {
    if (!window.confirm(`Lift the legal hold on ${caseReference(hold.ticketId)}? The normal retention period applies again.`)) {
      return
    }

    setLiftingId(hold.ticketId)
    setError(null)
    try {
      await liftLegalHold(hold.ticketId)
      setHolds(await getLegalHolds())
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not lift the legal hold.')
    } finally {
      setLiftingId(null)
    }
  }

  const overrides = customers.filter(customer => customer.retentionDays !== defaultCustomerDays)
  const hasFullAccess = customers.some(customer => customer.canModify)
  const canAddHold = hasManagePermission && hasFullAccess
  const canChangeCustomers = canUpdateCustomers && hasFullAccess

  const expiringTotal = dryRun ? dryRun.label30Within7Days + dryRun.label90Within7Days : 0
  const expiring = dryRun
    ? [
        { label: 'Label 30 days', count: dryRun.label30Within7Days, tone: 'blue' as const },
        { label: 'Label 90 days', count: dryRun.label90Within7Days, tone: 'purple' as const },
      ]
    : []

  return (
    <Page>
      <PageHeader
        title="Retention policy"
        description={(
          <>
            How long data is kept.{' '}
            {status === null
              ? ''
              : status.automaticCleanupEnabled
                ? 'Expired data with a 30 or 90 day retention period is deleted automatically and permanently.'
                : 'Automatic deletion is turned off: expired data is not deleted until it is enabled.'}
          </>
        )}
      />

      <Message>{error}</Message>

      <Card title="Default policy per data type" titleId="default-policy-title" flush>
        <Table label="Default policy per data type table">
          <thead>
            <tr>
              <th scope="col">Data type</th>
              <th scope="col">Retention</th>
              <th scope="col">Counted from</th>
              <th scope="col">Per-customer override</th>
              <th scope="col">When expired</th>
            </tr>
          </thead>
          <tbody>
            {policies.map(policy => (
              <tr role="row" key={policy.id}>
                <th role="rowheader" data-label="Data type" scope="row">{policy.dataType}</th>
                <td role="cell" data-label="Retention"><Badge tone={retentionTone(policy)}>{retentionText(policy)}</Badge></td>
                <td role="cell" data-label="Counted from">{policy.countedFrom}</td>
                <td role="cell" data-label="Per-customer override">{policy.canOverride ? 'Yes' : 'No'}</td>
                <td role="cell" data-label="When expired">{expiryLabels[policy.whenExpired]}</td>
              </tr>
            ))}
          </tbody>
        </Table>
        {loading && <EmptyText>Loading…</EmptyText>}
      </Card>

      <div className={styles.columns}>
        <Card
          title="Deletion run"
          titleId="deletion-run-title"
          badge={dryRun ? <Badge tone="green">Dry run {formatFullDateTime(dryRun.checkedAt)}</Badge> : undefined}
        >
          <div className={styles.run}>
            {dryRun ? (
              <>
                <DetailList
                  items={[
                    { label: 'Expired now', value: <><strong className={textStyles.mono}>{formatNumber(dryRun.expiredNow)}</strong> records</> },
                    { label: 'Within 7 days', value: <><strong className={textStyles.mono}>{formatNumber(expiringTotal)}</strong> records expire</> },
                    { label: 'Legal hold', value: `${formatNumber(dryRun.skippedLegalHold)} records skipped` },
                    { label: 'Unknown closure date', value: `${formatNumber(dryRun.unknownClosureDate)} records need manual review` },
                  ]}
                />
                {dryRun.categories.length > 0 && (
                  <Table label="Dry run per data type" className={styles.dryRunTable}>
                    <thead>
                      <tr>
                        <th scope="col">Data type</th>
                        <th scope="col">Expired</th>
                        <th scope="col">Within {dryRun.lookAheadDays} days</th>
                        <th scope="col">Unknown date</th>
                        <th scope="col">Legal hold</th>
                      </tr>
                    </thead>
                    <tbody>
                      {dryRun.categories.map(category => (
                        <tr role="row" key={category.dataType}>
                          <th role="rowheader" data-label="Data type" scope="row">{category.dataType}</th>
                          <td role="cell" data-label="Expired" className={textStyles.mono}>{formatNumber(category.expiredNow)}</td>
                          <td role="cell" data-label={`Within ${dryRun.lookAheadDays} days`} className={textStyles.mono}>{formatNumber(category.expiringSoon)}</td>
                          <td role="cell" data-label="Unknown date" className={textStyles.mono}>{formatNumber(category.unknownClosureDate)}</td>
                          <td role="cell" data-label="Legal hold" className={textStyles.mono}>{formatNumber(category.skippedLegalHold)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </Table>
                )}
                {dryRun.missingPolicies.length > 0 && (
                  <p className={textStyles.note}>No usable policy for: {dryRun.missingPolicies.join(', ')}. These are never deleted automatically.</p>
                )}
                <div className={styles.bars}>
                  {expiring.map(item => (
                    <div key={item.label} className={styles.bar}>
                      <div className={styles.barLabel}>
                        <span>{item.label}</span>
                        <strong className={textStyles.mono}>{formatNumber(item.count)}</strong>
                      </div>
                      <ProgressBar percent={expiringTotal === 0 ? 0 : (item.count / expiringTotal) * 100} tone={item.tone} />
                    </div>
                  ))}
                </div>
              </>
            ) : (
              <p className={textStyles.note}>Run a dry run to see what the deletion run would remove.</p>
            )}
            <div className={styles.runActions}>
              <Button variant="primary" type="button" loading={running} onClick={startDryRun}>Run dry run</Button>
              <p className={textStyles.note}>Shows what would be removed without deleting anything.</p>
            </div>
            {status && (
              <DetailList
                items={[
                  {
                    label: 'Automatic cleanup',
                    value: status.automaticCleanupEnabled ? `On, every ${formatNumber(status.intervalMinutes)} minutes` : 'Off',
                  },
                  {
                    label: 'Last run',
                    value: status.lastCleanupAt
                      ? `${formatFullDateTime(status.lastCleanupAt)} · ${status.lastCleanupSucceeded === false ? 'failed' : 'completed'}`
                      : 'No cleanup has run yet',
                  },
                  ...(status.lastCleanupDetails ? [{ label: 'Result', value: status.lastCleanupDetails }] : []),
                ]}
              />
            )}
          </div>
        </Card>

        <Card
          title="Legal hold"
          titleId="legal-hold-title"
          badge={<Badge tone="yellow">{holds.length} {holds.length === 1 ? 'case' : 'cases'}</Badge>}
          flush
        >
          {holds.length === 0 ? (
            <EmptyText>{loading ? 'Loading…' : 'No cases under legal hold.'}</EmptyText>
          ) : (
            <ul className={styles.holdList}>
              {holds.map(hold => (
                <li key={hold.ticketId} className={styles.holdItem}>
                  <div>
                    <p className={styles.holdTitle}>
                      <CaseLink id={hold.ticketId} /> {hold.customerName}
                    </p>
                    <p className={textStyles.note}>{hold.reason} · since {formatDate(hold.since)}</p>
                  </div>
                  {hasManagePermission && hold.canModify && (
                    <Button
                      type="button"
                      variant="secondary"
                      loading={liftingId === hold.ticketId}
                      onClick={() => removeHold(hold)}
                    >
                      Lift
                    </Button>
                  )}
                </li>
              ))}
            </ul>
          )}
          <div className={styles.holdFooter}>
            <p className={textStyles.note}>Cases under legal hold are excluded from deletion until a superuser lifts the hold.</p>
            {canAddHold && (
              <form className={styles.holdForm} onSubmit={addHold}>
                <TextField
                  containerClassName={styles.holdField}
                  placeholder="Case, e.g. CASE-0012"
                  aria-label="Case number"
                  value={holdCase}
                  onChange={event => setHoldCase(event.target.value)}
                />
                <TextField
                  containerClassName={styles.holdField}
                  placeholder="Reason"
                  aria-label="Reason"
                  maxLength={300}
                  value={holdReason}
                  onChange={event => setHoldReason(event.target.value)}
                />
                <Button variant="secondary" type="submit" loading={savingHold}>Set legal hold</Button>
              </form>
            )}
          </div>
        </Card>
      </div>

      <Card
        title="Customer overrides"
        titleId="customer-overrides-title"
        subtitle={`customers with a retention period other than ${defaultCustomerDays} days`}
        badge={canChangeCustomers ? <TextLink href="/customers">Change on the Customers page</TextLink> : undefined}
        flush
      >
        {overrides.length === 0 ? (
          <EmptyText>{loading ? 'Loading…' : 'Every customer uses the default retention period.'}</EmptyText>
        ) : (
          <Table label="Customer overrides table">
            <thead>
              <tr>
                <th scope="col">Customer</th>
                <th scope="col">Cases</th>
                <th scope="col">Evidence (default label)</th>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {overrides.map(customer => (
                <tr role="row" key={customer.id}>
                  <th role="rowheader" data-label="Customer" scope="row">{customer.name}</th>
                  <td role="cell" data-label="Cases" className={textStyles.mono}>{customer.retentionDays} days</td>
                  <td role="cell" data-label="Evidence (default label)" className={textStyles.mono}>{customer.retentionDays <= 30 ? 30 : 90} days</td>
                  <td role="cell" data-label="Status">{customer.status}</td>
                </tr>
              ))}
            </tbody>
          </Table>
        )}
      </Card>
    </Page>
  )
}
