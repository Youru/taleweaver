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
  /** The contract's affix (C6), when the company draws them. */
  affix?: ContractAffix | null
  /** The Vanguard's deadline in rounds played (C2), when the company has one. */
  roundLimit?: number | null
  /** A generated contract (C5): its seed, shown at the table (the same seed gives the same contract). */
  code?: number | null
}

/** Narrative and setup only (crawl-spec C6). */
export type ContractAffix = 'night' | 'pursuit' | 'inKind' | 'cleanJob'

/** The company's optional rules (crawl-spec C2, C3, C6), all off by default. */
export interface CompanyOptions {
  deadline: boolean
  returnEarly: boolean
  affixes: boolean
  /** C5: a contract of the board generated from the crawl modules. */
  generated?: boolean
}

export interface ChronicleEntry {
  game: string
  scenario: string
  title?: LocalizedText | null
  rank: number
  outcome: 'success' | 'ended' | 'gameOver' | 'abandoned'
  ending?: string | null
  at: string
  goldGained: number
  xpGained: number
  itemsGained: string[]
  encounters: LocalizedText[]
  fallen: string[]
  rounds?: number | null
  roundLimit?: number | null
  affix?: ContractAffix | null
  /** What became of the conclusion's bonus: kept, late, raised, inKind, withheld. */
  bonus?: 'kept' | 'late' | 'raised' | 'inKind' | 'withheld' | null
  bonusGold?: number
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
  options?: CompanyOptions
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
