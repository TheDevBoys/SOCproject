'use client'

import { useEffect, useRef, useState } from 'react'
import Link from 'next/link'
import SearchField from '../ui/SearchField'
import { usePermission } from '../../hooks/usePermission'
import { search } from '../../services/search'
import type { SearchResult } from '../../types/search'
import { formatShortDateTime } from '../../utils/dates'
import styles from './SearchBar.module.css'

const caseReference = (id: number) => `CASE-${String(id).padStart(4, '0')}`

export default function SearchBar() {
  const canReadAlerts = usePermission('alert.read')
  const canReadCases = usePermission('ticket.read')
  const [query, setQuery] = useState('')
  const [result, setResult] = useState<SearchResult | null>(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState('')
  const [open, setOpen] = useState(false)
  const box = useRef<HTMLDivElement>(null)

  const text = query.trim()

  useEffect(() => {
    if (text.length < 2) {
      setResult(null)
      setError('')
      setLoading(false)
      return
    }

    let cancelled = false
    setLoading(true)

    const timer = setTimeout(async () => {
      try {
        const data = await search(text)
        if (cancelled) return
        setResult(data)
        setError('')
      } catch (err) {
        if (cancelled) return
        setResult(null)
        setError(err instanceof Error ? err.message : 'Could not search.')
      } finally {
        if (!cancelled) setLoading(false)
      }
    }, 300)

    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [text])

  useEffect(() => {
    function closeOutside(event: MouseEvent) {
      if (box.current && !box.current.contains(event.target as Node)) setOpen(false)
    }

    document.addEventListener('mousedown', closeOutside)
    return () => document.removeEventListener('mousedown', closeOutside)
  }, [])

  if (!canReadAlerts && !canReadCases) return null

  const close = () => setOpen(false)
  const total = result ? result.alerts.length + result.cases.length + result.observables.length : 0

  return (
    <div ref={box} className={styles.search}>
      <SearchField
        id="global-search"
        aria-label="Search alerts, cases and observables"
        placeholder="Search alerts, cases and observables"
        value={query}
        onChange={event => {
          setQuery(event.target.value)
          setOpen(true)
        }}
        onFocus={() => setOpen(true)}
        onKeyDown={event => {
          if (event.key === 'Escape') close()
        }}
      />

      {open && text.length >= 2 && (
        <div className={styles.results} role="region" aria-label="Search results" aria-live="polite">
          {loading && <p className={styles.message}>Searching...</p>}
          {!loading && error && <p className={styles.error} role="alert">{error}</p>}
          {!loading && !error && result && total === 0 && (
            <p className={styles.message}>{`No results for "${result.query}".`}</p>
          )}

          {!loading && result && result.alerts.length > 0 && (
            <section>
              <h2>Alerts</h2>
              <ul>
                {result.alerts.map(alert => (
                  <li key={alert.id}>
                    <Link href={`/alert-queue?alert=${alert.id}`} onClick={close}>
                      <strong>{alert.title}</strong>
                      <span>
                        ALR-{alert.id} · {alert.severity} · {alert.customerName} · {formatShortDateTime(alert.timestamp)}
                      </span>
                    </Link>
                  </li>
                ))}
              </ul>
            </section>
          )}

          {!loading && result && result.cases.length > 0 && (
            <section>
              <h2>Cases</h2>
              <ul>
                {result.cases.map(item => (
                  <li key={item.id}>
                    <Link href={`/cases/${item.id}`} onClick={close}>
                      <strong>{item.title}</strong>
                      <span>
                        {caseReference(item.id)} · {item.status} · {item.customerName} · {formatShortDateTime(item.createdAt)}
                      </span>
                    </Link>
                  </li>
                ))}
              </ul>
            </section>
          )}

          {!loading && result && result.observables.length > 0 && (
            <section>
              <h2>Observables</h2>
              <ul>
                {result.observables.map(item => (
                  <li key={item.id}>
                    <Link href={`/cases/${item.ticketId}`} onClick={close}>
                      <strong className={styles.mono}>{item.value}</strong>
                      <span>
                        {item.type} · {item.verdict} · {caseReference(item.ticketId)} {item.ticketTitle}
                      </span>
                    </Link>
                  </li>
                ))}
              </ul>
            </section>
          )}
        </div>
      )}
    </div>
  )
}
