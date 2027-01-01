import Badge from '../../../../../src/components/ui/Badge'
import Icon, { type IconName } from '../../../../../src/components/ui/Icon'
import type { UserSession } from '../../../../../src/types/session'
import { countryName } from '../../../../../src/utils/countries'
import textStyles from '../../../../../src/components/ui/Text.module.css'
import { LinkButton } from '../../../../../src/components/ui/TextLink'
import styles from './SessionItem.module.css'

const icons: Record<UserSession['deviceType'], IconName> = {
  Desktop: 'monitor',
  Mobile: 'phone',
  Tablet: 'tablet',
  Unknown: 'monitor',
}

const relativeTime = new Intl.RelativeTimeFormat('en', { numeric: 'auto' })
const signInDate = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' })

export function sessionLabel(session: UserSession) {
  const device = session.deviceModel ?? (session.operatingSystem !== 'Unknown' ? session.operatingSystem : null)
  const browser = session.browser !== 'Unknown' ? session.browser : null
  return [device, browser].filter(Boolean).join(' · ') || 'Unknown device'
}

function lastActive(session: UserSession, now: number) {
  const minutes = Math.floor((now - new Date(session.lastActiveAt).getTime()) / 60_000)

  if (session.isCurrent || minutes < 5) return 'Active now'
  if (minutes < 60) return relativeTime.format(-minutes, 'minute')

  const hours = Math.floor(minutes / 60)
  if (hours < 24) return relativeTime.format(-hours, 'hour')

  const days = Math.floor(hours / 24)
  if (days < 7) return relativeTime.format(-days, 'day')

  return signInDate.format(new Date(session.lastActiveAt))
}

export default function SessionItem({ session, now, disabled, revoking, onRevoke }: {
  session: UserSession
  now: number
  disabled: boolean
  revoking: boolean
  onRevoke: (session: UserSession) => void
}) {
  const label = sessionLabel(session)

  return (
    <li className={styles.item}>
      <span className={styles.icon}>
        <Icon name={icons[session.deviceType] ?? 'monitor'} />
      </span>
      <div className={styles.details}>
        <p className={styles.device}>
          {label}
          {session.isCurrent && <Badge tone="green">This session</Badge>}
        </p>
        <p className={textStyles.note}>
          {countryName(session.country)} · {lastActive(session, now)}
        </p>
        <p className={textStyles.note}>Signed in {signInDate.format(new Date(session.createdAt))}</p>
      </div>
      {!session.isCurrent && (
        <LinkButton className={styles.signOut} disabled={disabled} aria-busy={revoking}
          aria-label={`Sign out ${label}`} onClick={() => onRevoke(session)}>
          {revoking ? 'Signing out…' : 'Sign out'}
        </LinkButton>
      )}
    </li>
  )
}
