import Badge, { type BadgeTone } from '../../../../../src/components/ui/Badge'
import Card from '../../../../../src/components/ui/Card'
import EmptyText from '../../../../../src/components/ui/EmptyText'
import textStyles from '../../../../../src/components/ui/Text.module.css'
import type { OpenAccessRequest } from '../../../../../src/types/customerAccess'
import { durationText } from '../../../../../src/utils/accessRequests'
import { formatShortDateTime } from '../../../../../src/utils/dates'
import styles from './AccessRequests.module.css'

const statusTones: Record<OpenAccessRequest['status'], BadgeTone> = {
  Pending: 'yellow',
  Approved: 'green',
  Rejected: 'red',
}

export default function MyRequests({ requests }: { requests: OpenAccessRequest[] }) {
  return (
    <Card title="My requests" titleId="my-requests-title" flush>
      {requests.length === 0 ? (
        <EmptyText>You have not requested access yet.</EmptyText>
      ) : (
        <ul className={styles.list}>
          {requests.map(request => (
            <li key={request.id}>
              <div className={styles.requestHeader}>
                <strong>{request.customerName}</strong>
                <Badge tone={statusTones[request.status]}>{request.status}</Badge>
              </div>
              <p>{request.reason}</p>
              <p className={textStyles.note}>
                Duration: {durationText(request)} · Requested {formatShortDateTime(request.requestedAt)}
                {request.decidedAt && ` · ${request.status} ${formatShortDateTime(request.decidedAt)}`}
              </p>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}
