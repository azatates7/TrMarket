// Display helpers shared by the pages.

// "capital_increase_rights" -> "Capital increase rights"
export const typeLabel = (type: string) => {
  const text = type.replaceAll('_', ' ')
  return text.charAt(0).toUpperCase() + text.slice(1)
}

// "grossPerShare" -> "Gross per share"
export const fieldLabel = (key: string) => {
  const text = key.replace(/([A-Z])/g, ' $1').toLowerCase()
  return text.charAt(0).toUpperCase() + text.slice(1)
}

// Event fields without the "kind" discriminator and without empty values.
export const fieldEntries = (fields?: Record<string, unknown>) =>
  Object.entries(fields ?? {}).filter(([k, v]) => k !== 'kind' && v !== null && v !== undefined && v !== '')

export const dateTime = (iso: string) =>
  new Date(iso).toLocaleString('en-GB', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Europe/Istanbul' })

export const percent = (value?: number | null) =>
  value === undefined || value === null ? '-' : `${value > 0 ? '+' : ''}${value.toFixed(2)} %`

export const planDelay: Record<string, string> = {
  free: 'Events appear 24 hours after publication on the Free plan.',
  developer: 'Events appear 15 minutes after publication on the Developer plan.',
}
