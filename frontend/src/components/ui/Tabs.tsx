import Link from 'next/link'
import styles from './Tabs.module.css'

type TabsProps<Id extends string> = {
  label: string
  items: { id: Id; label: string; href?: string }[]
  selected: Id
  onSelect?: (id: Id) => void
}

export default function Tabs<Id extends string>({ label, items, selected, onSelect }: TabsProps<Id>) {
  return (
    <nav className={styles.tabs} aria-label={label}>
      {items.map(item => {
        const active = item.id === selected
        const className = [styles.tab, active && styles.selected].filter(Boolean).join(' ')

        return item.href ? (
          <Link key={item.id} href={item.href} className={className} aria-current={active ? 'page' : undefined}>{item.label}</Link>
        ) : (
          <button key={item.id} type="button" className={className} aria-pressed={active} onClick={() => onSelect?.(item.id)}>
            {item.label}
          </button>
        )
      })}
    </nav>
  )
}
