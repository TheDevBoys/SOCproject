const countryNames = new Intl.DisplayNames(['en'], { type: 'region', fallback: 'none' })

export function countryName(code: string | null): string {
  if (!code || !/^[A-Z]{2}$/.test(code)) return 'Unknown location'
  return countryNames.of(code) ?? 'Unknown location'
}
