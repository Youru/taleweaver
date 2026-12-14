import type { LocalizedText } from '@/shared/lib/localized'

/** Mirrors Taleweaver.Api.Engine.PartyPreparation: the party being made, and what the scenario's rules allow. */
export interface PartyPreparation {
  choices: PartyChoice[]
  hiddenShown: boolean
  min: number
  max: number
  gold: number
  goldLeft: number
  xp: number
  custom: boolean
  adventurers: AdventurerOffer[]
  kits: StarterKit[]
  itemsOpen: boolean
  items: { item: string; price: number; /** A Unique Item drawn for the Store: one copy for the whole party. */ unique?: boolean }[]
  maxItems?: number | null
  disciplines: string[]
  maxDisciplines?: number | null
  /** Quick Start: the cards drawn for free, handed out after the departure; without an item, the GM draws it (Item Loot). */
  drawn?: { item?: string | null; tiers?: string[] | null }[]
  /** The error code of what prevents the departure. */
  missing?: string | null
  /** A game started midway (midway-start-spec): the sheet is copied, the party enters a step of the GM's choice. */
  midway?: boolean
  entryNode?: string | null
  /** The encounter played just before the entry, as "lastEncounter" reads it. */
  lastEncounter?: string | null
  /** Codes of what the GM is told without being stopped (Midway.ChooseActiveGroup…). */
  notices?: string[]
  /** The scenario of the file the sheet was imported from. */
  importedFrom?: string | null
  /** What the imported file held and this game does not know: catalogue ids, names. */
  leftOut?: string[]
}

/** The part of a save, or of an Act's export, a game can start from. */
export interface SheetFile {
  scenario: string
  campaign: unknown
}

/** The Adventure Sheet copied midway: what is left out is kept, a list given replaces the sheet's. */
export interface MidwaySheet {
  gold?: number
  /** Flags and campaign variables: null takes one away. */
  variables?: Record<string, boolean | number | string | null>
  achievements?: { id: string; adventurer?: string }[]
  unlockedUpgrades?: string[]
  revealedHiddenCards?: string[]
  stash?: string[]
}

/** One adventurer as their sheet says: XP not spent, catalogue ids. What is left out is kept. */
export interface AdventurerSheet {
  adventurer: string
  xp?: number
  disciplines?: string[]
  equipped?: string[]
  pack?: string[]
  injured?: boolean
  unselectable?: boolean
}

export interface PartyChoice {
  adventurer: string
  kit?: string | null
  items?: string[] | null
  disciplines?: string[] | null
}

/** A change of a choice: what is left out is kept, an empty kit takes the kit away. */
export interface ChoiceChange {
  kit?: string
  items?: string[]
  disciplines?: string[]
}

export interface AdventurerOffer {
  name: string
  id: string
  image?: string | null
  /** Still to unlock in the story. */
  hidden: boolean
  /** The story takes them along. */
  required: boolean
}

export interface StarterKit {
  id: string
  name: LocalizedText
  adventurer?: string | null
  items: string[]
  disciplines: string[]
}

export type PreparationCommand =
  | ({ type: 'choose'; adventurer: string } & ChoiceChange)
  | { type: 'remove'; adventurer: string }
  | { type: 'hidden'; shown: boolean }
  | { type: 'setOut' }
  | { type: 'entry'; node: string }
  | { type: 'lastEncounter'; node: string | null }
  | { type: 'sheet'; sheet: MidwaySheet }
  | { type: 'adventurerSheet'; sheet: AdventurerSheet }
  | { type: 'import'; file: SheetFile }
  | { type: 'activeGroup'; adventurers: string[] }
