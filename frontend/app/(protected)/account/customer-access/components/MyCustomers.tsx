import Card from '../../../../../src/components/ui/Card'
import type { GrantedAccessLevel, MyCustomerAccess } from '../../../../../src/types/customerAccess'
import { formatShortDateTime } from '../../../../../src/utils/dates'
import styles from './AccessRequests.module.css'

const levelLabels: Record<GrantedAccessLevel, string> = {
  ReadOnly: 'Read only',
  FullAccess: 'Full access',
}

const levelBadges: Record<GrantedAccessLevel, string> = {
  ReadOnly: styles.readOnly,
  FullAccess: styles.approved,
}

export default function MyCustomers({ customers }: { customers: MyCustomerAccess[] }) {
  return (
    <Card title="My customers" titleId="my-customers-title" flush>
      {customers.length === 0 ? (
        <p className={styles.empty}>You do not have access to any customers yet.</p>
      ) : (
        <ul className={styles.list}>
          {customers.map(customer => (
            <li key={customer.customerId}>
              <div className={styles.requestHeader}>
                <strong>{customer.customerName}</strong>
                <span className={[styles.badge, levelBadges[customer.accessLevel]].join(' ')}>{levelLabels[customer.accessLevel]}</span>
              </div>
              <p className={styles.meta}>
                {customer.expiresAt ? `Access until ${formatShortDateTime(customer.expiresAt)}` : 'No end date'}
              </p>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}
