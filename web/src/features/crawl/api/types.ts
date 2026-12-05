import type { CampaignState, GameView } from '@/features/games'
import type { LocalizedText } from '@/shared/lib/localized'

/** free: any Rank; ordered: the next Rank after each success; epic: Rank 1 to the last, a defeat ends the run. */
export type CompanyRule = 'free' | 'ordered' | 'epic'

export type CompanyStatus = 'active' | 'finished' | 'archived'

/** A contract of the board: only what the cover of a Crawl scenario tells, nothing hidden. */
export interface ContractCard {
  scenario: string
  title: LocalizedText
  rank: number
  kind: string
  lootLevel?: string | null
  encounters: number
  minutes: number
  packs: string[]
  /** Already won by the company: drawn after the others. */
  done: boolean
}

export interface ChronicleEntry {
  game: string
  scenario: string
  title?: LocalizedText | null
  rank: number
  outcome: 'success' | 'ended' | 'gameOver'
  ending?: string | null
  at: string
  goldGained: number
  xpGained: number
  itemsGained: string[]
  encounters: LocalizedText[]
  fallen: string[]
}

export interface Company {
  id: string
  name: string
  rule: CompanyRule
  startRank: number
  rank: number
  status: CompanyStatus
  createdAt: string
  updatedAt: string
  /** Null until a first contract is concluded. */
  party?: CampaignState | null
  currentGame?: string | null
  currentScenario?: string | null
  board: { seed: number; redraws: number; rank?: number | null }
  /** Adventurers unlocked for this company: offered with the base ones when its party is made. */
  unlockedAdventurers?: string[]
  chronicle: ChronicleEntry[]
}

export interface CompanyView {
  company: Company
  boardRank: number
  board: ContractCard[]
  canRedraw: boolean
  maxRank: number
  ranks: number[]
  /** The contract in progress ended and was settled by this read. */
  currentGameFinished: boolean
}

export interface CompanySummary {
  id: string
  name: string
  rule: CompanyRule
  rank: number
  status: CompanyStatus
  gold: number
  adventurers: string[]
  successes: number
  failures: number
  updatedAt: string
  currentGame?: string | null
}

export interface LaunchResponse {
  company: CompanyView
  game: GameView
}
