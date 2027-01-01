'use client'

import { Children, useCallback, useEffect, useId, useRef, useState, type ReactNode } from 'react'
import Button from './Button'
import styles from './ActionMenu.module.css'

const menuWidth = 220
const gap = 4

type ActionMenuProps = {
  label: string
  disabled?: boolean
  children: ReactNode
}

// A popover sits above the page, so a card or scrolling table cannot cut it off.
// The browser closes it on Escape or a click outside. A single action is shown directly.
export default function ActionMenu({ label, disabled, children }: ActionMenuProps) {
  const id = useId()
  const container = useRef<HTMLDivElement>(null)
  const menu = useRef<HTMLDivElement>(null)
  const [open, setOpen] = useState(false)

  const place = useCallback(() => {
    if (!container.current || !menu.current) return

    const { left, top, bottom } = container.current.getBoundingClientRect()
    const { clientWidth, clientHeight } = document.documentElement
    const above = top > clientHeight - bottom

    Object.assign(menu.current.style, {
      left: `${Math.max(gap, Math.min(left, clientWidth - menuWidth - gap))}px`,
      top: above ? 'auto' : `${bottom + gap}px`,
      bottom: above ? `${clientHeight - top + gap}px` : 'auto',
    })
  }, [])

  useEffect(() => {
    if (!open) return

    window.addEventListener('scroll', place, true)
    window.addEventListener('resize', place)
    return () => {
      window.removeEventListener('scroll', place, true)
      window.removeEventListener('resize', place)
    }
  }, [open, place])

  const actions = Children.toArray(children)
  if (actions.length < 2) return actions

  return (
    <div ref={container}>
      <Button variant="secondary" aria-label={label} aria-expanded={open} disabled={disabled} popoverTarget={id}>⋯</Button>
      <div
        ref={menu}
        id={id}
        popover="auto"
        role="group"
        aria-label={label}
        className={styles.menu}
        style={{ width: menuWidth }}
        onBeforeToggle={event => { if (event.newState === 'open') place() }}
        onToggle={event => setOpen(event.newState === 'open')}
        onClick={() => menu.current?.hidePopover()}
      >
        {actions}
      </div>
    </div>
  )
}
