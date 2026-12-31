'use client'

import { useAuth } from '../../../../src/hooks/useAuth'
import Badge from '../../../../src/components/ui/Badge'
import Card from '../../../../src/components/ui/Card'
import textStyles from '../../../../src/components/ui/Text.module.css'
import TextField from '../../../../src/components/ui/TextField'
import { roleLabel } from '../../../../src/types/roleLabels'
import { canRequestAccess } from '../../../../src/utils/accessRequests'
import styles from '../page.module.css'

export default function AccountProfile() {
  const { user } = useAuth()

  if (!user) return null

  const role = roleLabel(user.role, user.roleName)
  const initials = user.name.trim().split(/\s+/).slice(0, 2)
    .map(part => Array.from(part)[0] ?? '').join('').toUpperCase()
  const customerAccess = user.role === 'Superuser' ? 'All customers' : user.customerAccessCount === 1 ? '1 customer' : `${user.customerAccessCount} customers`

  return (
    <div className={styles.content}>
      <Card label={user.name}>
        <div className={styles.profile}>
          <div className={styles.avatar}><span aria-hidden="true">{initials}</span></div>
          <div>
            <h2>{user.name}</h2>
            <p>{user.email}</p>
            <Badge tone="purple" className={styles.role}>{role}</Badge>
          </div>
        </div>
      </Card>
      <Card title="General information" titleId="general-title">
        <div className={styles.fields}>
          <TextField id="account-name" label="Name" value={user.name} readOnly className={styles.readOnly} />
          <TextField id="account-email" label="Email address" type="email" value={user.email} readOnly className={styles.readOnly} />
          <TextField id="account-role" label="Role" value={role} readOnly className={styles.readOnly} />
          <TextField id="account-access" label="Customer access" value={customerAccess} readOnly className={styles.readOnly} />
        </div>
        <p className={[textStyles.note, styles.help].join(' ')}>Your role and customer access are managed by a superuser.{canRequestAccess(user.role) && ' You can request temporary access to a customer under Customer access.'}</p>
      </Card>
    </div>
  )
}
