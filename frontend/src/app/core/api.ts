import type {
  ApiKeyCreated, EventDto, FundDetail, FundDto, FundMetrics, FundPrices, JobRun, Me, Page, TokenResult, Usage,
} from './types'

/*
 * Session:
 * - The access token (60 min) lives in memory and in sessionStorage, so a page reload keeps the session
 *   but closing the tab ends it. localStorage is not used: a token there would survive the browser session.
 * - Any 401 clears the session and calls the handler set with onSessionExpired (the app shows the login page).
 * - Every HTTP call of the UI goes through this file.
 */
const TOKEN_KEY = 'trmarket.accessToken'

let accessToken: string | null = readToken()
let sessionExpiredHandler: (() => void) | null = null

export const onSessionExpired = (handler: () => void) => { sessionExpiredHandler = handler }
export const hasSession = () => accessToken !== null

function readToken(): string | null {
  try { return sessionStorage.getItem(TOKEN_KEY) } catch { return null }
}

function saveToken(token: string | null) {
  accessToken = token
  try {
    if (token) sessionStorage.setItem(TOKEN_KEY, token)
    else sessionStorage.removeItem(TOKEN_KEY)
  } catch { /* memory only */ }
}

export class ApiError extends Error {
  constructor(message: string, readonly status: number) { super(message) }
}

async function request<T>(url: string, init: RequestInit = {}): Promise<T> {
  const headers: Record<string, string> = { ...(init.headers as Record<string, string> | undefined) }
  if (accessToken) headers['Authorization'] = `Bearer ${accessToken}`
  if (init.body) headers['Content-Type'] = 'application/json'

  const res = await fetch(url, { ...init, headers })
  if (res.status === 401 && accessToken) {
    saveToken(null)
    sessionExpiredHandler?.()
  }
  if (!res.ok) {
    // The API returns ProblemDetails: "detail" or, for validation errors, the first message in "errors".
    const problem = await res.json().catch(() => null)
    const validation = problem?.errors ? Object.values(problem.errors as Record<string, string[]>).flat()[0] : undefined
    throw new ApiError(problem?.detail ?? problem?.title ?? validation ?? `Request failed (${res.status})`, res.status)
  }
  if (res.status === 204) return undefined as T
  return res.json() as Promise<T>
}

const query = (params: Record<string, string | number | undefined>) => {
  const q = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== '') q.set(k, String(v))
  const s = q.toString()
  return s ? `?${s}` : ''
}

export async function login(username: string, password: string): Promise<void> {
  const token = await request<TokenResult>('/v1/auth/token', { method: 'POST', body: JSON.stringify({ username, password }) })
  saveToken(token.accessToken)
}

export const logout = () => saveToken(null)

export const getMe = () => request<Me>('/v1/me')
export const getUsage = () => request<Usage>('/v1/usage')
export const createApiKey = () => request<ApiKeyCreated>('/v1/account/api-key', { method: 'POST' })
export const revokeApiKey = () => request<void>('/v1/account/api-key', { method: 'DELETE' })

export const getEvents = (p: { ticker?: string; type?: string; cursor?: string; limit?: number }) =>
  request<Page<EventDto>>(`/v1/events${query(p)}`)

export const getFunds = (p: { type?: string; manager?: string; cursor?: string }) =>
  request<Page<FundDto>>(`/v1/funds${query(p)}`)
export const getFund = (code: string) => request<FundDetail>(`/v1/funds/${encodeURIComponent(code)}`)
export const getFundPrices = (code: string) => request<FundPrices>(`/v1/funds/${encodeURIComponent(code)}/prices`)
export const getFundMetrics = (code: string) => request<FundMetrics>(`/v1/funds/${encodeURIComponent(code)}/metrics`)

export const getJobRuns = (job?: string) => request<JobRun[]>(`/v1/admin/job-runs${query({ job, limit: 100 })}`)
