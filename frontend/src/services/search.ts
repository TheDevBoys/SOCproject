import { apiFetch } from './api'
import type { SearchResult } from '../types/search'

export function search(query: string) {
  return apiFetch<SearchResult>(`/search?q=${encodeURIComponent(query)}`)
}
