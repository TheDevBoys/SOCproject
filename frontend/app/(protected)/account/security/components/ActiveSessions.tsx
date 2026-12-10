'use client'

import { useCallback, useEffect, useRef, useState } from 'react'
import Button from '../../../../../src/components/ui/Button'
import Card from '../../../../../src/components/ui/Card'
import FormError from '../../../../../src/components/auth/FormError'
import { ApiError } from '../../../../../src/services/api'
import { getSessions, revokeOtherSessions, revokeSession } from '../../../../../src/services/sessions'
import type { UserSession } from '../../../../../src/types/session'
import SessionItem from './SessionItem'
import SignOutOthersDialog from './SignOutOthersDialog'
import styles from './ActiveSessions.module.css'

function errorText(error: unknown, fallback: string) {
  return error instanceof ApiError && error.status < 500 ? error.message : fallback
}

export default function ActiveSessions() {
  const [sessions, setSessions] = useState<UserSession[] | null>(null)
  const [loadError, setLoadError] = useState('')
  const [actionError, setActionError] = useState('')
  const [revokingId, setRevokingId] = useState<string | null>(null)
  const [confirmOpen, setConfirmOpen] = useState(false)
  const [revokingOthers, setRevokingOthers] = useState(false)
  const [now, setNow] = useState(() => Date.now())
  const latestRequest = useRef(0)

  const load = useCallback(async () => {
    const request = ++latestRequest.current

    try {
      const result = await getSessions()
      if (request !== latestRequest.current) return
      setSessions(result)
      setNow(Date.now())
      setLoadError('')
    } catch (error) {
      if (request !== latestRequest.current) return
      setLoadError(errorText(error, 'Could not load your sessions. Try again later.'))
    }
  }, [])

  useEffect(() => {
    void load()
    const reload = () => {
      if (document.visibilityState === 'visible') void load()
    }
    const timer = window.setInterval(() => setNow(Date.now()), 60_000)
    document.addEventListener('visibilitychange', reload)
    return () => {
      window.clearInterval(timer)
      document.removeEventListener('visibilitychange', reload)
    }
  }, [load])

  async function handleRevoke(session: UserSession) {
    setActionError('')
    setRevokingId(session.id)

    try {
      await revokeSession(session.id)
    } catch (error) {
      setActionError(errorText(error, 'Could not sign out this session. Try again later.'))
    } finally {
      setRevokingId(null)
      await load()
    }
  }

  async function handleRevokeOthers() {
    setActionError('')
    setRevokingOthers(true)

    try {
      await revokeOtherSessions()
      setConfirmOpen(false)
    } catch (error) {
      setActionError(errorText(error, 'Could not sign out the other sessions. Try again later.'))
      setConfirmOpen(false)
    } finally {
      setRevokingOthers(false)
      await load()
    }
  }

  const busy = revokingId !== null || revokingOthers
  const otherCount = sessions?.filter(session => !session.isCurrent).length ?? 0

  return (
    <Card title="Active sessions" titleId="sessions-title" flush>
      {sessions === null && !loadError && (
        <ul className={styles.list} aria-busy="true" aria-label="Loading sessions">
          {[0, 1, 2].map(row => (
            <li key={row} className={styles.skeletonRow}>
              <span className={styles.skeletonIcon} />
              <span className={styles.skeletonLines}>
                <span className={styles.skeletonLine} />
                <span className={styles.skeletonLineShort} />
              </span>
            </li>
          ))}
        </ul>
      )}

      {loadError && (
        <div className={styles.state}>
          <FormError message={loadError} />
          <Button variant="secondary" onClick={() => {
            setLoadError('')
            setSessions(null)
            void load()
          }}>Try again</Button>
        </div>
      )}

      {sessions !== null && !loadError && (
        <>
          {sessions.length === 0 ? (
            <p className={styles.empty}>No active sessions found.</p>
          ) : (
            <ul className={styles.list} aria-labelledby="sessions-title">
              {sessions.map(session => (
                <SessionItem key={session.id} session={session} now={now} disabled={busy}
                  revoking={revokingId === session.id} onRevoke={handleRevoke} />
              ))}
            </ul>
          )}

          <div className={styles.footer}>
            {actionError && <FormError message={actionError} />}
            {otherCount > 0 ? (
              <Button variant="secondary" disabled={busy} onClick={() => setConfirmOpen(true)}>
                Sign out all other sessions
              </Button>
            ) : (
              <p className={styles.note}>You are not signed in anywhere else.</p>
            )}
          </div>
        </>
      )}

      {confirmOpen && (
        <SignOutOthersDialog count={otherCount} busy={revokingOthers}
          onConfirm={handleRevokeOthers} onClose={() => setConfirmOpen(false)} />
      )}
    </Card>
  )
}
