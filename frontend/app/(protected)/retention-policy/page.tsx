'use client'

import Link from 'next/link'
import { useCallback, useEffect, useState, type FormEvent } from 'react'
import Button from '../../../src/components/ui/Button'
import Card from '../../../src/components/ui/Card'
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
import { parseApiDate } from '../../../src/utils/dates'
import styles from './page.module.css'
import cardStyles from '../../../src/components/ui/CardTable.module.css'
import type { Customer } from '../../../src/types/customer'
import type { ExpiryAction, LegalHold, RetentionDryRun, RetentionPolicy, RetentionStatus } from '../../../src/types/retention'

type RetentionTone = 'short' | 'long' | 'mixed' | 'neutral'

// The default retention period of a customer. Other values are shown as an override.
const defaultCustomerDays = 90

const expiryLabels: Record<ExpiryAction, string> = {
  Delete: 'Deleted',
  DeleteWithCase: 'Deleted with the case',
  Archive: 'Archived',
  Keep: 'Never deleted',
}

const formatNumber = (value: number) => value.toLocaleString('en-US')

function formatDate(value: string) {
  return new Date(parseApiDate(value)).toLocaleDateString('en-GB', { day: '2-digit', month: '2-digit', year: 'numeric' })
}

function formatDateTime(value: string) {
  return new Date(parseApiDate(value)).toLocaleString('en-GB', { dateStyle: 'medium', timeStyle: 'short' })
}

// "30 days" or the note, for example "Follows the case".
function retentionText(policy: RetentionPolicy) {
  return policy.retentionPeriodInDays !== null ? `${policy.retentionPeriodInDays} days` : policy.retentionNote ?? '-'
}

// Colour of the retention pill: short (30 days), long (90 days), mixed (a choice) or neutral.
function retentionTone(policy: RetentionPolicy): RetentionTone {
  if (policy.retentionPeriodInDays !== null) {
    return policy.retentionPeriodInDays <= 30 ? 'short' : 'long'
  }
  return policy.retentionNote?.includes(' or ') ? 'mixed' : 'neutral'
}

function caseReference(id: number) {
  return `CASE-${String(id).padStart(4, '0')}`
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
        { label: 'Label 30 days', count: dryRun.label30Within7Days, tone: 'short' as const },
        { label: 'Label 90 days', count: dryRun.label90Within7Days, tone: 'long' as const },
      ]
    : []

  return (
    <main className={styles.main}>
      <div className={styles.pageHeader}>
        <h1>Retention policy</h1>
        <p>
          How long data is kept.{' '}
          {status === null
            ? ''
            : status.automaticCleanupEnabled
              ? 'Expired data with a 30 or 90 day retention period is deleted automatically and permanently.'
              : 'Automatic deletion is turned off: expired data is not deleted until it is enabled.'}
        </p>
      </div>

      {error && <p role="alert" className={styles.error}>{error}</p>}

      <Card title="Default policy per data type" titleId="default-policy-title" flush>
        <div className={styles.tableScroll} role="region" aria-label="Default policy per data type table" tabIndex={0}>
          <table className={`${styles.table} ${cardStyles.cards}`} role="table">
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
                  <td role="cell" data-label="Retention"><span className={[styles.pill, styles[retentionTone(policy)]].join(' ')}>{retentionText(policy)}</span></td>
                  <td role="cell" data-label="Counted from">{policy.countedFrom}</td>
                  <td role="cell" data-label="Per-customer override">{policy.canOverride ? 'Yes' : 'No'}</td>
                  <td role="cell" data-label="When expired">{expiryLabels[policy.whenExpired]}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {loading && <p className={styles.cardNote}>Loading…</p>}
      </Card>

      <div className={styles.columns}>
        <Card
          title="Deletion run"
          titleId="deletion-run-title"
          badge={dryRun ? <span className={styles.successBadge}>Dry run {formatDateTime(dryRun.checkedAt)}</span> : undefined}
        >
          {dryRun ? (
            <>
              <dl className={styles.details}>
                <div><dt>Expired now</dt><dd><strong className={styles.number}>{formatNumber(dryRun.expiredNow)}</strong> records</dd></div>
                <div><dt>Within 7 days</dt><dd><strong className={styles.number}>{formatNumber(expiringTotal)}</strong> records expire</dd></div>
                <div><dt>Legal hold</dt><dd>{formatNumber(dryRun.skippedLegalHold)} records skipped</dd></div>
                <div><dt>Unknown closure date</dt><dd>{formatNumber(dryRun.unknownClosureDate)} records need manual review</dd></div>
              </dl>
              {dryRun.categories.length > 0 && (
                <div className={styles.tableScroll} role="region" aria-label="Dry run per data type" tabIndex={0}>
                  <table className={`${styles.table} ${cardStyles.cards}`} role="table">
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
                          <td role="cell" data-label="Expired" className={styles.number}>{formatNumber(category.expiredNow)}</td>
                          <td role="cell" data-label={`Within ${dryRun.lookAheadDays} days`} className={styles.number}>{formatNumber(category.expiringSoon)}</td>
                          <td role="cell" data-label="Unknown date" className={styles.number}>{formatNumber(category.unknownClosureDate)}</td>
                          <td role="cell" data-label="Legal hold" className={styles.number}>{formatNumber(category.skippedLegalHold)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
              {dryRun.missingPolicies.length > 0 && (
                <p className={styles.holdMeta}>No usable policy for: {dryRun.missingPolicies.join(', ')}. These are never deleted automatically.</p>
              )}
              <div className={styles.bars}>
                {expiring.map(item => (
                  <div key={item.label} className={styles.bar}>
                    <div className={styles.barLabel}>
                      <span>{item.label}</span>
                      <strong className={styles.number}>{formatNumber(item.count)}</strong>
                    </div>
                    <div className={styles.track} aria-hidden="true">
                      <div
                        className={[styles.fill, styles[item.tone]].join(' ')}
                        style={{ width: `${expiringTotal === 0 ? 0 : (item.count / expiringTotal) * 100}%` }}
                      />
                    </div>
                  </div>
                ))}
              </div>
            </>
          ) : (
            <p className={styles.holdMeta}>Run a dry run to see what the deletion run would remove.</p>
          )}
          <div className={styles.runActions}>
            <Button variant="primary" type="button" loading={running} onClick={startDryRun}>Run dry run</Button>
            <p>Shows what would be removed without deleting anything.</p>
          </div>
          {status && (
            <dl className={styles.details}>
              <div>
                <dt>Automatic cleanup</dt>
                <dd>{status.automaticCleanupEnabled ? `On, every ${formatNumber(status.intervalMinutes)} minutes` : 'Off'}</dd>
              </div>
              <div>
                <dt>Last run</dt>
                <dd>
                  {status.lastCleanupAt
                    ? `${formatDateTime(status.lastCleanupAt)} · ${status.lastCleanupSucceeded === false ? 'failed' : 'completed'}`
                    : 'No cleanup has run yet'}
                </dd>
              </div>
              {status.lastCleanupDetails && <div><dt>Result</dt><dd>{status.lastCleanupDetails}</dd></div>}
            </dl>
          )}
        </Card>

        <Card
          title="Legal hold"
          titleId="legal-hold-title"
          badge={<span className={styles.warningBadge}>{holds.length} {holds.length === 1 ? 'case' : 'cases'}</span>}
          flush
        >
          {holds.length === 0 ? (
            <p className={styles.holdFooter}>{loading ? 'Loading…' : 'No cases under legal hold.'}</p>
          ) : (
            <ul className={styles.holdList}>
              {holds.map(hold => (
                <li key={hold.ticketId} className={styles.holdItem}>
                  <div>
                    <p className={styles.holdTitle}>
                      <Link href={`/cases/${hold.ticketId}`} className={styles.caseLink}>{caseReference(hold.ticketId)}</Link> {hold.customerName}
                    </p>
                    <p className={styles.holdMeta}>{hold.reason} · since {formatDate(hold.since)}</p>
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
            <p>Cases under legal hold are excluded from deletion until a superuser lifts the hold.</p>
            {canAddHold && (
              <form className={styles.holdForm} onSubmit={addHold}>
                <input
                  className={styles.input}
                  placeholder="Case, e.g. CASE-0012"
                  aria-label="Case number"
                  value={holdCase}
                  onChange={event => setHoldCase(event.target.value)}
                />
                <input
                  className={styles.input}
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
        badge={canChangeCustomers ? <Link href="/customers" className={styles.caseLink}>Change on the Customers page</Link> : undefined}
        flush
      >
        {overrides.length === 0 ? (
          <p className={styles.cardNote}>{loading ? 'Loading…' : 'Every customer uses the default retention period.'}</p>
        ) : (
          <div className={styles.tableScroll} role="region" aria-label="Customer overrides table" tabIndex={0}>
            <table className={`${styles.table} ${cardStyles.cards}`} role="table">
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
                    <td role="cell" data-label="Cases" className={styles.number}>{customer.retentionDays} days</td>
                    <td role="cell" data-label="Evidence (default label)" className={styles.number}>{customer.retentionDays <= 30 ? 30 : 90} days</td>
                    <td role="cell" data-label="Status">{customer.status}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </main>
  )
}
