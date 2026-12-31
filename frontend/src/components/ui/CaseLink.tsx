import { caseReference } from '../../utils/cases'
import styles from './Text.module.css'
import TextLink from './TextLink'

export default function CaseLink({ id }: { id: number }) {
  return <TextLink href={`/cases/${id}`} className={styles.mono}>{caseReference(id)}</TextLink>
}
