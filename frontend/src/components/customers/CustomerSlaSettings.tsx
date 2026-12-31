'use client'

import { useEffect, useRef, useState, type FormEvent } from 'react'
import Badge from '../ui/Badge'
import Button from '../ui/Button'
import Card from '../ui/Card'
import DropDown from '../ui/DropDown'
import SelectField from '../ui/SelectField'
import TextField from '../ui/TextField'
import { usePermission } from '../../hooks/usePermission'
import type { Customer } from '../../types/customer'
import { getCustomerSla, updateCustomerSla } from '../../services/sla'
import type { CustomerSlaSettings as Settings, DayOfWeek, Priority, SlaClock, SlaTarget } from '../../types/sla'
import { slaClockLabels } from '../../utils/sla'
import styles from './CustomerSlaSettings.module.css'
import cardStyles from '../ui/CardTable.module.css'

const weekDays: { day: DayOfWeek; label: string }[] = [
  { day: 'Monday', label: 'Mon' },
  { day: 'Tuesday', label: 'Tue' },
  { day: 'Wednesday', label: 'Wed' },
  { day: 'Thursday', label: 'Thu' },
  { day: 'Friday', label: 'Fri' },
  { day: 'Saturday', label: 'Sat' },
  { day: 'Sunday', label: 'Sun' },
]

const validDays = new Set<DayOfWeek>(weekDays.map(item => item.day))
const validPriorities = new Set<Priority>(['Critical', 'High', 'Medium', 'Low'])
const validClocks = new Set<SlaClock>(Object.keys(slaClockLabels) as SlaClock[])

type CustomerSlaSettingsProps = {
  customers: Customer[]
  customersLoading: boolean
  customersError?: string | null
}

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

function parseTimeToSeconds(value: string): number | null {
  const match = /^([01]\d|2[0-3]):([0-5]\d)(?::([0-5]\d))?$/.exec(value)
  if (!match) return null
  return Number(match[1]) * 3600 + Number(match[2]) * 60 + Number(match[3] ?? '0')
}

function validateSettings(settings: Settings): string | null {
  if (settings.businessDays.length === 0) {
    return 'Select at least one business day.'
  }

  if (settings.businessDays.some(day => !validDays.has(day))) {
    return 'Business days contain an unknown day.'
  }

  const startSeconds = parseTimeToSeconds(toApiTime(settings.businessHoursStart))
  const endSeconds = parseTimeToSeconds(toApiTime(settings.businessHoursEnd))
  if (startSeconds === null || endSeconds === null) {
    return 'Enter valid business hours start and end times.'
  }

  if (startSeconds >= endSeconds) {
    return 'Business hours must end after they start.'
  }

  if (
    !Number.isInteger(settings.warningThresholdPercent) ||
    settings.warningThresholdPercent < 1 ||
    settings.warningThresholdPercent > 99
  ) {
    return 'Warning threshold must be a whole number between 1 and 99.'
  }

  const priorities = settings.targets.map(target => target.priority)
  if (
    priorities.length !== 4 ||
    new Set(priorities).size !== 4 ||
    priorities.some(priority => !validPriorities.has(priority))
  ) {
    return 'Enter SLA times for each priority: Critical, High, Medium and Low.'
  }

  for (const target of settings.targets) {
    if (!validClocks.has(target.clock)) {
      return `Choose a clock for priority ${target.priority}.`
    }

    if (
      !Number.isInteger(target.responseMinutes) ||
      target.responseMinutes < 1 ||
      target.responseMinutes > 525600
    ) {
      return `For priority ${target.priority}, response time must be a whole number between 1 and 525,600 minutes.`
    }

    if (
      !Number.isInteger(target.resolutionMinutes) ||
      target.resolutionMinutes < 1 ||
      target.resolutionMinutes > 525600
    ) {
      return `For priority ${target.priority}, resolution time must be a whole number between 1 and 525,600 minutes.`
    }

    if (target.resolutionMinutes < target.responseMinutes) {
      return `For priority ${target.priority}, the resolution time cannot be shorter than the response time.`
    }

    if (
      !Number.isInteger(target.normPercent) ||
      target.normPercent < 1 ||
      target.normPercent > 100
    ) {
      return `For priority ${target.priority}, target within SLA must be a whole number between 1 and 100%.`
    }
  }

  return null
}

// The SLA settings of one customer ("Adjust per customer organisation" in the standard SLA).
export default function CustomerSlaSettings({
  customers,
  customersLoading,
  customersError = null,
}: CustomerSlaSettingsProps) {
  const hasManagePermission = usePermission('sla.manage')

  const [customerId, setCustomerId] = useState<number | null>(null)
  const [settings, setSettings] = useState<Settings | null>(null)
  const [saved, setSaved] = useState<Settings | null>(null)
  const [loading, setLoading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const selectedCustomerIdRef = useRef<number | null>(null)

  useEffect(() => {
    selectedCustomerIdRef.current = customerId
  }, [customerId])

  useEffect(() => {
    if (customersLoading) return

    setCustomerId(current => {
      if (current !== null && customers.some(customer => customer.id === current)) {
        return current
      }
      return customers[0]?.id ?? null
    })
  }, [customers, customersLoading])

  useEffect(() => {
    setSettings(null)
    setSaved(null)
    setError(null)
    setMessage(null)

    if (customerId === null) {
      setLoading(false)
      return
    }

    // Ignore the answer if another customer was selected in the meantime.
    let cancelled = false
    setLoading(true)

    getCustomerSla(customerId)
      .then(data => {
        if (cancelled || data.customerId !== customerId) return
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

  const readOnlyCustomer = customers.some(customer => customer.id === customerId && !customer.canModify)
  const canManage = hasManagePermission && !readOnlyCustomer
  const activeSettings = settings && settings.customerId === customerId ? settings : null
  const activeSaved = saved && saved.customerId === customerId ? saved : null
  const isLoading = loading || (customerId === null && (customersLoading || customers.length > 0))
  const displayError = error ?? (customers.length === 0 ? customersError : null)

  function handleCustomerChange(nextCustomerId: number) {
    if (saving || nextCustomerId === customerId) return
    setSettings(null)
    setSaved(null)
    setError(null)
    setMessage(null)
    setLoading(true)
    setCustomerId(nextCustomerId)
  }

  function update(changes: Partial<Settings>) {
    setSettings(current => (current && current.customerId === customerId ? { ...current, ...changes } : current))
    setMessage(null)
  }

  function toggleDay(day: DayOfWeek) {
    if (!activeSettings) return
    const days = activeSettings.businessDays.includes(day)
      ? activeSettings.businessDays.filter(item => item !== day)
      : [...activeSettings.businessDays, day]
    update({ businessDays: days })
  }

  function updateTarget(priority: SlaTarget['priority'], changes: Partial<SlaTarget>) {
    if (!activeSettings) return
    update({
      targets: activeSettings.targets.map(target => (target.priority === priority ? { ...target, ...changes } : target)),
    })
  }

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!canManage || !activeSettings || customerId === null || saving) return

    const validationError = validateSettings(activeSettings)
    if (validationError) {
      setError(validationError)
      setMessage(null)
      return
    }

    const targetCustomerId = customerId
    setSaving(true)
    setError(null)
    setMessage(null)

    try {
      const result = await updateCustomerSla(targetCustomerId, {
        businessDays: activeSettings.businessDays,
        businessHoursStart: toApiTime(activeSettings.businessHoursStart),
        businessHoursEnd: toApiTime(activeSettings.businessHoursEnd),
        warningThresholdPercent: activeSettings.warningThresholdPercent,
        targets: activeSettings.targets,
      })
      if (selectedCustomerIdRef.current !== targetCustomerId || result.customerId !== targetCustomerId) {
        return
      }
      setSettings(result)
      setSaved(result)
      setMessage('SLA settings saved. New values apply to new tickets; running tickets keep their original terms.')
    } catch (err) {
      if (selectedCustomerIdRef.current === targetCustomerId) {
        setError(err instanceof Error ? err.message : 'Could not save the SLA settings.')
      }
    } finally {
      setSaving(false)
    }
  }

  const badge = activeSettings && (
    <Badge tone={activeSettings.isDefault ? 'gray' : 'blue'}>
      {activeSettings.isDefault ? 'Standard SLA' : 'Custom SLA'}
    </Badge>
  )

  return (
    <Card title="SLA settings" titleId="customer-sla-title" badge={badge}>
      <div className={styles.content}>
        <p className={styles.intro}>
          Response and resolution times per priority for one customer. A customer without its own settings uses the
          standard SLA.
          {!hasManagePermission
            ? ' You can view these values; changing them requires the Manage SLA settings permission.'
            : readOnlyCustomer && ' You have read-only access to this customer.'}
        </p>

        {customers.length > 0 && (
          <div className={styles.customerPicker}>
            <SelectField
              id="sla-customer"
              label="Customer"
              value={customerId ?? ''}
              disabled={saving}
              onChange={event => handleCustomerChange(Number(event.target.value))}
            >
              {customers.map(customer => (
                <option key={customer.id} value={customer.id}>{customer.name}</option>
              ))}
            </SelectField>
          </div>
        )}

        {displayError && <p role="alert" className={styles.error}>{displayError}</p>}
        {message && <p role="status" className={styles.success}>{message}</p>}

        {!isLoading && customers.length === 0 && !displayError && (
          <p className={styles.muted}>There are no customers yet.</p>
        )}

        {isLoading && <p className={styles.muted}>Loading…</p>}

        {!isLoading && activeSettings && (
          <form onSubmit={save} noValidate>
            <fieldset className={styles.fieldset} disabled={!canManage || saving}>
              <div className={styles.tableScroll}>
                <table className={`${styles.table} ${cardStyles.cards}`} role="table">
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
                    {activeSettings.targets.map(target => (
                      <tr role="row" key={target.priority}>
                        <th role="rowheader" data-label="Priority" scope="row">{target.priority}</th>
                        <td role="cell" data-label="Response time (min)">
                          <input
                            type="number"
                            min={1}
                            max={525600}
                            step={1}
                            className={styles.number}
                            aria-label={`${target.priority} response time in minutes`}
                            value={target.responseMinutes}
                            onChange={event => updateTarget(target.priority, { responseMinutes: Number(event.target.value) })}
                          />
                          <span className={styles.hint}>{formatMinutes(target.responseMinutes)}</span>
                        </td>
                        <td role="cell" data-label="Resolution time (min)">
                          <input
                            type="number"
                            min={1}
                            max={525600}
                            step={1}
                            className={styles.number}
                            aria-label={`${target.priority} resolution time in minutes`}
                            value={target.resolutionMinutes}
                            onChange={event => updateTarget(target.priority, { resolutionMinutes: Number(event.target.value) })}
                          />
                          <span className={styles.hint}>{formatMinutes(target.resolutionMinutes)}</span>
                        </td>
                        <td role="cell" data-label="Clock">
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
                        <td role="cell" data-label="Target within SLA (%)">
                          <input
                            type="number"
                            min={1}
                            max={100}
                            step={1}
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
                        checked={activeSettings.businessDays.includes(day)}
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
                  value={activeSettings.businessHoursStart.slice(0, 5)}
                  onChange={event => update({ businessHoursStart: event.target.value })}
                />
                <TextField
                  id="sla-hours-end"
                  label="Business hours end"
                  type="time"
                  value={activeSettings.businessHoursEnd.slice(0, 5)}
                  onChange={event => update({ businessHoursEnd: event.target.value })}
                />
                <TextField
                  id="sla-warning"
                  label="Warn at (% of the term)"
                  type="number"
                  min={1}
                  max={99}
                  step={1}
                  value={activeSettings.warningThresholdPercent}
                  onChange={event => update({ warningThresholdPercent: Number(event.target.value) })}
                />
              </div>

              <p className={styles.muted}>
                Business hours are in Dutch time. The business-hours clock does not run on Dutch national holidays.
              </p>

              {canManage && (
                <div className={styles.actions}>
                  <Button type="submit" loading={saving}>Save SLA settings</Button>
                  <Button type="button" variant="secondary" onClick={() => { setSettings(activeSaved); setError(null); setMessage(null) }}>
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
