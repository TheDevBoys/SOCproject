import type { Severity } from '../../types/ticket'
import Badge, { type BadgeTone } from './Badge'

const tones: Record<Severity, BadgeTone> = {
  Critical: 'red',
  High: 'orange',
  Medium: 'yellow',
  Low: 'gray',
}

type SeverityBadgeProps = {
  severity: Severity
  label?: string
}

export default function SeverityBadge({ severity, label }: SeverityBadgeProps) {
  return <Badge tone={tones[severity]}>{label && `${label}: `}{severity}</Badge>
}
