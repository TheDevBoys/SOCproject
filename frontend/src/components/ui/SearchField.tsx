import type { ComponentProps } from 'react'
import TextField from './TextField'

type SearchFieldProps = Omit<ComponentProps<typeof TextField>, 'type'>

export default function SearchField(props: SearchFieldProps) {
  return (
    <TextField
      // De API accepteert zoektermen tot 200 tekens.
      maxLength={200}
      {...props}
      type="search"
      placeholder={props.placeholder ?? 'Search...'}
      aria-label={props['aria-label'] ?? 'Search'}
    />
  )
}