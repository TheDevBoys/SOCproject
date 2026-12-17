import Card from '../../../../../src/components/ui/Card'
import type { OpenAccessRequest } from '../../../../../src/types/customerAccess'
import { durationText } from '../../../../../src/utils/accessRequests'
import { formatShortDateTime } from '../../../../../src/utils/dates'
import styles from './AccessRequests.module.css'

const statusBadges: Record<OpenAccessRequest['status'], string> = {
  Pending: styles.pending,
  Approved: styles.approved,
  Rejected: styles.rejected,
}

export default function MyRequests({ requests }: { requests: OpenAccessRequest[] }) {
  return (
    <Card title="My requests" titleId="my-requests-title" flush>
      {requests.length === 0 ? (
        <p className={styles.empty}>You have not requested access yet.</p>
      ) : (
        <ul className={styles.list}>
          {requests.map(request => (
            <li key={request.id}>
              <div className={styles.requestHeader}>
                <strong>{request.customerName}</strong>
                <span className={[styles.badge, statusBadges[request.status]].join(' ')}>{request.status}</span>
              </div>
              <p>{request.reason}</p>
              <p className={styles.meta}>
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
