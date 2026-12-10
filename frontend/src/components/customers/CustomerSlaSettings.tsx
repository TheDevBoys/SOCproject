'use client'

import { useEffect, useState, type FormEvent } from 'react'
import Button from '../ui/Button'
import Card from '../ui/Card'
import DropDown from '../ui/DropDown'
import SelectField from '../ui/SelectField'
import TextField from '../ui/TextField'
import { usePermission } from '../../hooks/usePermission'
import { getCustomers } from '../../services/customers'
import type { CustomerSummary } from '../../types/customer'
import { getCustomerSla, updateCustomerSla } from '../../services/sla'
import type { CustomerSlaSettings as Settings, DayOfWeek, SlaClock, SlaTarget } from '../../types/sla'
import { slaClockLabels } from '../../utils/sla'
import styles from './CustomerSlaSettings.module.css'

const weekDays: { day: DayOfWeek; label: string }[] = [
  { day: 'Monday', label: 'Mon' },
  { day: 'Tuesday', label: 'Tue' },
  { day: 'Wednesday', label: 'Wed' },
  { day: 'Thursday', label: 'Thu' },
  { day: 'Friday', label: 'Fri' },
  { day: 'Saturday', label: 'Sat' },
  { day: 'Sunday', label: 'Sun' },
]

// "240" -> "4h", "90" -> "1h 30m"
function formatMinutes(minutes: number) {
  if (!Number.isFinite(minutes) || minutes <= 0) return ''
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60
  if (hours === 0) return `${rest}m`
  return rest === 0 ? `${hours}h` : `${hours}h ${rest}m`
}

// <input type="time"> gives "08:00"; the backend expects "08:00:00".
function toApiTime(value: string) {
  return value.length === 5 ? `${value}:00` : value
}

// The SLA settings of one customer ("Adjust per customer organisation" in the standard SLA).
export default function CustomerSlaSettings() {
  const canManage = usePermission('sla.manage')

  const [customers, setCustomers] = useState<CustomerSummary[]>([])
  const [customerId, setCustomerId] = useState<number | null>(null)
  const [settings, setSettings] = useState<Settings | null>(null)
  const [saved, setSaved] = useState<Settings | null>(null)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)

  useEffect(() => {
    getCustomers()
      .then(list => {
        setCustomers(list)
        if (list.length > 0) setCustomerId(list[0].id)
        else setLoading(false)
      })
      .catch(err => {
        setError(err instanceof Error ? err.message : 'Could not load customers.')
        setLoading(false)
      })
  }, [])

  useEffect(() => {
    if (customerId === null) return

    // Ignore the answer if another customer was selected in the meantime.
    let cancelled = false
    setLoading(true)
    setError(null)
    setMessage(null)

    getCustomerSla(customerId)
      .then(data => {
        if (cancelled) return
        setSettings(data)
        setSaved(data)
      })
      .catch(err => {
        if (!cancelled) setError(err instanceof Error ? err.message : 'Could not load the SLA settings.')
      })
      .finally(() => {
        if (!cancelled) setLoading(false)
      })

    return () => {
      cancelled = true
    }
  }, [customerId])

  function update(changes: Partial<Settings>) {
    setSettings(current => (current ? { ...current, ...changes } : current))
    setMessage(null)
  }

  function toggleDay(day: DayOfWeek) {
    if (!settings) return
    const days = settings.businessDays.includes(day)
      ? settings.businessDays.filter(item => item !== day)
      : [...settings.businessDays, day]
    update({ businessDays: days })
  }

  function updateTarget(priority: SlaTarget['priority'], changes: Partial<SlaTarget>) {
    if (!settings) return
    update({
      targets: settings.targets.map(target => (target.priority === priority ? { ...target, ...changes } : target)),
    })
  }

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!settings || customerId === null) return

    setSaving(true)
    setError(null)
    setMessage(null)

    try {
      const result = await updateCustomerSla(customerId, {
        businessDays: settings.businessDays,
        businessHoursStart: toApiTime(settings.businessHoursStart),
        businessHoursEnd: toApiTime(settings.businessHoursEnd),
        warningThresholdPercent: settings.warningThresholdPercent,
        targets: settings.targets,
      })
      setSettings(result)
      setSaved(result)
      setMessage('SLA settings saved. New values apply to new tickets; running tickets keep their original terms.')
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save the SLA settings.')
    } finally {
      setSaving(false)
    }
  }

  const badge = settings && (
    <span className={settings.isDefault ? styles.defaultBadge : styles.customBadge}>
      {settings.isDefault ? 'Standard SLA' : 'Custom SLA'}
    </span>
  )

  return (
    <Card title="SLA settings" titleId="customer-sla-title" badge={badge}>
      <div className={styles.content}>
        <p className={styles.intro}>
          Response and resolution times per priority for one customer. A customer without its own settings uses the
          standard SLA.
          {!canManage && ' You can view these values; changing them requires the Manage SLA settings permission.'}
        </p>

        {customers.length > 0 && (
          <div className={styles.customerPicker}>
            <SelectField
              id="sla-customer"
              label="Customer"
              value={customerId ?? ''}
              onChange={event => setCustomerId(Number(event.target.value))}
            >
              {customers.map(customer => (
                <option key={customer.id} value={customer.id}>{customer.name}</option>
              ))}
            </SelectField>
          </div>
        )}

        {error && <p role="alert" className={styles.error}>{error}</p>}
        {message && <p role="status" className={styles.success}>{message}</p>}

        {!loading && customers.length === 0 && !error && (
          <p className={styles.muted}>There are no customers yet.</p>
        )}

        {loading && <p className={styles.muted}>Loading…</p>}

        {!loading && settings && (
          <form onSubmit={save} noValidate>
            <fieldset className={styles.fieldset} disabled={!canManage || saving}>
              <div className={styles.tableScroll}>
                <table className={styles.table}>
                  <caption className={styles.caption}>Terms per priority</caption>
                  <thead>
                    <tr>
                      <th scope="col">Priority</th>
                      <th scope="col">Response time (min)</th>
                      <th scope="col">Resolution time (min)</th>
                      <th scope="col">Clock</th>
                      <th scope="col">Target within SLA (%)</th>
                    </tr>
                  </thead>
                  <tbody>
                    {settings.targets.map(target => (
                      <tr key={target.priority}>
                        <th scope="row">{target.priority}</th>
                        <td>
                          <input
                            type="number"
                            min={1}
                            className={styles.number}
                            aria-label={`${target.priority} response time in minutes`}
                            value={target.responseMinutes}
                            onChange={event => updateTarget(target.priority, { responseMinutes: Number(event.target.value) })}
                          />
                          <span className={styles.hint}>{formatMinutes(target.responseMinutes)}</span>
                        </td>
                        <td>
                          <input
                            type="number"
                            min={1}
                            className={styles.number}
                            aria-label={`${target.priority} resolution time in minutes`}
                            value={target.resolutionMinutes}
                            onChange={event => updateTarget(target.priority, { resolutionMinutes: Number(event.target.value) })}
                          />
                          <span className={styles.hint}>{formatMinutes(target.resolutionMinutes)}</span>
                        </td>
                        <td>
                          <DropDown
                            aria-label={`${target.priority} clock`}
                            value={target.clock}
                            onChange={event => updateTarget(target.priority, { clock: event.target.value as SlaClock })}
                          >
                            {Object.entries(slaClockLabels).map(([value, label]) => (
                              <option key={value} value={value}>{label}</option>
                            ))}
                          </DropDown>
                        </td>
                        <td>
                          <input
                            type="number"
                            min={1}
                            max={100}
                            className={styles.number}
                            aria-label={`${target.priority} target percentage within SLA`}
                            value={target.normPercent}
                            onChange={event => updateTarget(target.priority, { normPercent: Number(event.target.value) })}
                          />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div className={styles.grid}>
                <fieldset className={styles.days}>
                  <legend>Business days</legend>
                  {weekDays.map(({ day, label }) => (
                    <label key={day}>
                      <input
                        type="checkbox"
                        checked={settings.businessDays.includes(day)}
                        onChange={() => toggleDay(day)}
                      />
                      {label}
                    </label>
                  ))}
                </fieldset>
                <TextField
                  id="sla-hours-start"
                  label="Business hours start"
                  type="time"
                  value={settings.businessHoursStart.slice(0, 5)}
                  onChange={event => update({ businessHoursStart: event.target.value })}
                />
                <TextField
                  id="sla-hours-end"
                  label="Business hours end"
                  type="time"
                  value={settings.businessHoursEnd.slice(0, 5)}
                  onChange={event => update({ businessHoursEnd: event.target.value })}
                />
                <TextField
                  id="sla-warning"
                  label="Warn at (% of the term)"
                  type="number"
                  min={1}
                  max={99}
                  value={settings.warningThresholdPercent}
                  onChange={event => update({ warningThresholdPercent: Number(event.target.value) })}
                />
              </div>

              <p className={styles.muted}>
                Business hours are in Dutch time. The business-hours clock does not run on Dutch national holidays.
              </p>

              {canManage && (
                <div className={styles.actions}>
                  <Button type="submit" loading={saving}>Save SLA settings</Button>
                  <Button type="button" variant="secondary" onClick={() => { setSettings(saved); setError(null); setMessage(null) }}>
                    Undo changes
                  </Button>
                </div>
              )}
            </fieldset>
          </form>
        )}
      </div>
    </Card>
  )
}
