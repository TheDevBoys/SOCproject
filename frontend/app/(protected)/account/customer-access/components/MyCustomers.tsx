import Badge, { type BadgeTone } from '../../../../../src/components/ui/Badge'
import Card from '../../../../../src/components/ui/Card'
import EmptyText from '../../../../../src/components/ui/EmptyText'
import textStyles from '../../../../../src/components/ui/Text.module.css'
import type { GrantedAccessLevel, MyCustomerAccess } from '../../../../../src/types/customerAccess'
import { formatShortDateTime } from '../../../../../src/utils/dates'
import styles from './AccessRequests.module.css'

const levelLabels: Record<GrantedAccessLevel, string> = {
  ReadOnly: 'Read only',
  FullAccess: 'Full access',
}

const levelTones: Record<GrantedAccessLevel, BadgeTone> = {
  ReadOnly: 'blue',
  FullAccess: 'green',
}

export default function MyCustomers({ customers }: { customers: MyCustomerAccess[] }) {
  return (
    <Card title="My customers" titleId="my-customers-title" flush>
      {customers.length === 0 ? (
        <EmptyText>You do not have access to any customers yet.</EmptyText>
      ) : (
        <ul className={styles.list}>
          {customers.map(customer => (
            <li key={customer.customerId}>
              <div className={styles.requestHeader}>
                <strong>{customer.customerName}</strong>
                <Badge tone={levelTones[customer.accessLevel]}>{levelLabels[customer.accessLevel]}</Badge>
              </div>
              <p className={textStyles.note}>
                {customer.expiresAt ? `Access until ${formatShortDateTime(customer.expiresAt)}` : 'No end date'}
              </p>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}
