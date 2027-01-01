import Badge, { type BadgeTone } from '../../../../src/components/ui/Badge'
import type { TicketStatus } from '../../../../src/types/ticket'

const tones: Record<TicketStatus, BadgeTone> = {
  New: 'outline',
  Open: 'purple',
  'Waiting on customer': 'blue',
  Resolved: 'green',
  Closed: 'gray',
}

export default function CaseStatusBadge({ status }: { status: TicketStatus }) {
  return <Badge tone={tones[status]}>{status}</Badge>
}
