import Link from 'next/link'
import styles from './AuthForm.module.css'

export default function AuthLink({ href, children }: { href: string; children: string }) {
  return <Link href={href} className={styles.link}>{children}</Link>
}
