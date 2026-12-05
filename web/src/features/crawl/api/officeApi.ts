import { http } from '@/shared/api/http'
import type { ContractCard } from './types'

export interface VoteCount {
  scenario: string
  votes: number
}

/** The GM's side of the office room. */
export interface OfficeRoomView {
  code: string
  status: string
  lanAddresses: string[]
  seats: { id: string; displayName: string; color: string; connected: boolean; vote?: string | null }[]
  tally: VoteCount[]
}

/** What a phone sees at the office: a white list (crawl-spec C8). */
export interface OfficePhoneView {
  code: string
  seat: string
  company: string
  rank: number
  inContract: boolean
  board: ContractCard[]
  myVote?: string | null
  tally: VoteCount[]
}

const e = encodeURIComponent
const seat = (token: string) => ({ Authorization: `Seat ${token}` })

export const officeGmApi = {
  get: (id: string, signal?: AbortSignal) => http<OfficeRoomView>(`/api/companies/${e(id)}/room`, { signal }),
  open: (id: string) => http<OfficeRoomView>(`/api/companies/${e(id)}/room`, { method: 'POST' }),
  close: (id: string) => http<OfficeRoomView>(`/api/companies/${e(id)}/room`, { method: 'DELETE' }),
}

export const officePhoneApi = {
  join: (code: string, displayName: string, color: string) =>
    http<{ seatId: string; seatToken: string; view: OfficePhoneView }>(`/api/rooms/${e(code)}/office/seats`, {
      method: 'POST',
      body: { displayName, color },
    }),
  view: (code: string, token: string, signal?: AbortSignal) =>
    http<OfficePhoneView>(`/api/rooms/${e(code)}/office`, { headers: seat(token), signal }),
  vote: (code: string, token: string, scenario: string | null) =>
    http<OfficePhoneView>(`/api/rooms/${e(code)}/office/vote`, {
      method: 'PUT',
      headers: seat(token),
      body: { scenario },
    }),
}
