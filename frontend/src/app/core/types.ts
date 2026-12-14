// Shapes of the API responses (JSON: camelCase properties, snake_case enum values).

export type Plan = 'free' | 'developer' | 'pro' | 'business'
export type Role = 'user' | 'admin'
export type Importance = 'low' | 'medium' | 'high'

export const EVENT_TYPES = [
  'dividend',
  'capital_increase_rights',
  'capital_increase_bonus',
  'share_buyback',
  'merger_acquisition',
  'board_change',
  'financial_report',
  'material_event',
  'insider_trade',
  'other',
] as const
export type EventType = (typeof EVENT_TYPES)[number]

export interface TokenResult {
  accessToken: string
  tokenType: string
  expiresIn: number
}

export interface Me {
  username: string
  plan: Plan
  role: Role
  hasApiKey: boolean
}

export interface Page<T> {
  items: T[]
  nextCursor?: string
}

export interface EventDto {
  id: string
  ticker?: string
  companyName?: string
  type: EventType
  importance: Importance
  publishedAt: string
  title: string
  summary?: string
  fields?: Record<string, unknown> & { kind: string }
  source: { provider: string; url: string; originalLanguage: string }
  translation: { available: boolean; machine: boolean }
}

export interface FundDto {
  code: string
  name: string
  manager?: string
  type?: string
  currency: string
}

export interface FundDetail {
  fund: FundDto
  lastPriceDate?: string
  lastPrice?: number
  returnsPercent: { oneMonth?: number; threeMonths?: number; yearToDate?: number; oneYear?: number }
}

export interface FundPrices {
  code: string
  from: string
  to: string
  prices: { date: string; price: number }[]
}

export interface FundMetrics {
  code: string
  observations: number
  returnOneYearPercent?: number
  volatilityOneYearPercent?: number
  maxDrawdownOneYearPercent?: number
}

export interface Usage {
  plan: Plan
  usedToday: number
  dailyQuota?: number
  usedThisMonth: number
  monthlyQuota?: number
}

export interface ApiKeyCreated {
  apiKey: string
  header: string
  note: string
}

export interface JobRun {
  job: string
  startedAt: string
  finishedAt: string
  succeeded: boolean
  processed: number
  error?: string
}
