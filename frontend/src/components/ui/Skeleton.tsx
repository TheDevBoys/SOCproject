import styles from './Skeleton.module.css'

export default function Skeleton({ className }: { className?: string }) {
  return <span className={[styles.skeleton, className].filter(Boolean).join(' ')} />
}
