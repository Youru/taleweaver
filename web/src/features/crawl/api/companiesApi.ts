import { http } from '@/shared/api/http'
import type { CompanyOptions, CompanyRule, CompanySummary, CompanyView, LaunchResponse } from './types'

/** What the settings of a company may change; options: all three, or left as they are. */
export interface CompanyChange {
  name?: string
  rank?: number
  archived?: boolean
  unlockedAdventurers?: string[]
  options?: CompanyOptions
}

const companies = '/api/companies'
const e = encodeURIComponent

export const companiesApi = {
  list: (signal?: AbortSignal) => http<CompanySummary[]>(companies, { signal }),
  ranks: (signal?: AbortSignal) => http<number[]>(`${companies}/ranks`, { signal }),
  get: (id: string, signal?: AbortSignal) => http<CompanyView>(`${companies}/${e(id)}`, { signal }),
  create: (name: string, rule: CompanyRule, startRank: number, options?: CompanyOptions) =>
    http<CompanyView>(companies, { method: 'POST', body: { name, rule, startRank, options } }),
  update: (id: string, change: CompanyChange) =>
    http<CompanyView>(`${companies}/${e(id)}`, { method: 'PATCH', body: change }),
  redraw: (id: string) => http<CompanyView>(`${companies}/${e(id)}/board/redraw`, { method: 'POST' }),
  launch: (id: string, scenario: string) =>
    http<LaunchResponse>(`${companies}/${e(id)}/contracts`, { method: 'POST', body: { scenario } }),
  exportUrl: (id: string) => `${companies}/${e(id)}/export`,
  import: (file: unknown) => http<CompanyView>(`${companies}/import`, { method: 'POST', body: file }),
  remove: (id: string) => http<void>(`${companies}/${e(id)}`, { method: 'DELETE' }),
}
