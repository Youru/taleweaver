import { http } from '@/shared/api/http'
import type { CompanyRule, CompanySummary, CompanyView, LaunchResponse } from './types'

const companies = '/api/companies'
const e = encodeURIComponent

export const companiesApi = {
  list: (signal?: AbortSignal) => http<CompanySummary[]>(companies, { signal }),
  ranks: (signal?: AbortSignal) => http<number[]>(`${companies}/ranks`, { signal }),
  get: (id: string, signal?: AbortSignal) => http<CompanyView>(`${companies}/${e(id)}`, { signal }),
  create: (name: string, rule: CompanyRule, startRank: number) =>
    http<CompanyView>(companies, { method: 'POST', body: { name, rule, startRank } }),
  update: (id: string, change: { name?: string; rank?: number; archived?: boolean; unlockedAdventurers?: string[] }) =>
    http<CompanyView>(`${companies}/${e(id)}`, { method: 'PATCH', body: change }),
  redraw: (id: string) => http<CompanyView>(`${companies}/${e(id)}/board/redraw`, { method: 'POST' }),
  launch: (id: string, scenario: string) =>
    http<LaunchResponse>(`${companies}/${e(id)}/contracts`, { method: 'POST', body: { scenario } }),
  exportUrl: (id: string) => `${companies}/${e(id)}/export`,
  import: (file: unknown) => http<CompanyView>(`${companies}/import`, { method: 'POST', body: file }),
  remove: (id: string) => http<void>(`${companies}/${e(id)}`, { method: 'DELETE' }),
}
