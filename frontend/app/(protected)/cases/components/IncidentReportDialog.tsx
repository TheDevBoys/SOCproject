'use client'

import { useState, type FormEvent } from 'react'
import Button from '../../../../src/components/ui/Button'
import { createIncidentReport, maxReportTextLength } from '../../../../src/services/tickets'
import type { Ticket } from '../../../../src/types/ticket'
import UserDialog from '../../users-roles/components/UserDialog'
import styles from '../page.module.css'

type IncidentReportDialogProps = {
  ticket: Ticket
  caseReference: string
  onClose: () => void
  onCreated: (ticket: Ticket) => void
}

export default function IncidentReportDialog({ ticket, caseReference, onClose, onCreated }: IncidentReportDialogProps) {
  const [summary, setSummary] = useState('')
  const [recommendations, setRecommendations] = useState('')
  const [summaryError, setSummaryError] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving) return

    if (summary.trim() === '') {
      setSummaryError('Enter a summary for the customer.')
      return
    }

    setError(null)
    setSaving(true)
    try {
      await createIncidentReport(ticket.id, {
        summary: summary.trim(),
        recommendations: recommendations.trim() || undefined,
      })
      onCreated(ticket)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not create the report.')
      setSaving(false)
    }
  }

  return (
    <UserDialog
      title={`Create report for ${caseReference}`}
      description="Write the report in English. The customer can download it. The case details, SLA times and timeline are added automatically. A case gets only one report, so check the text before you save."
      busy={saving}
      onClose={onClose}
    >
      <form className={styles.form} onSubmit={save} noValidate>
        <label className={styles.textAreaLabel}>
          Summary
          <textarea
            className={styles.textArea}
            value={summary}
            onChange={event => {
              setSummary(event.target.value)
              setSummaryError(null)
            }}
            maxLength={maxReportTextLength}
            placeholder="What happened, what the impact was and how it was solved"
            disabled={saving}
            required
            data-autofocus
            aria-invalid={summaryError ? true : undefined}
            aria-describedby={summaryError ? 'report-summary-error' : undefined}
          />
        </label>
        {summaryError && <p id="report-summary-error" role="alert" className={styles.fieldError}>{summaryError}</p>}

        <label className={styles.textAreaLabel}>
          Recommendations (optional)
          <textarea
            className={styles.textArea}
            value={recommendations}
            onChange={event => setRecommendations(event.target.value)}
            maxLength={maxReportTextLength}
            placeholder="For example: enable MFA for all mailboxes, train the finance team"
            disabled={saving}
          />
        </label>

        {error && <p role="alert" className={styles.error}>{error}</p>}
        <div className={styles.formActions}>
          <Button variant="secondary" disabled={saving} onClick={onClose}>Cancel</Button>
          <Button type="submit" loading={saving}>Create report</Button>
        </div>
      </form>
    </UserDialog>
  )
}
