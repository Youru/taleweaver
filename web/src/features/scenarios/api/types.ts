import type { LocalizedText } from '@/shared/lib/localized'

/** Mirrors Taleweaver.Api.Storage.ScenarioSummary. */
export interface ScenarioSummary {
  id: string
  title: LocalizedText
  kind?: string
  packs: string[]
  /** "wip": a placeholder, not encoded yet. */
  status?: string
  /** A Crawl's Rank, 1 to 7. */
  rank?: number
  /** Presets to play it out of a campaign: a Bounty with some is launched by itself. */
  quickStart?: QuickStart[]
}

/** A preset of a Bounty's Quick Start Rules, as the launch dialog tells it. */
export interface QuickStart {
  id: string
  name?: LocalizedText
  xpPerAdventurer: number
  goldPerAdventurer: number
  draws?: { text?: LocalizedText }[]
}

/** The parts of Taleweaver.Api.Content.Scenario the front reads. */
export interface Scenario {
  id: string
  title: LocalizedText
  start: string
  /** A Crawl's Store: that of each of its Story Rounds that names none. */
  store?: Store
  nodes: ScenarioNode[]
  variables?: ScenarioVariable[]
  /** A campaign folder's chapters, in order. */
  chapters?: { id: string; title?: LocalizedText }[]
}

/** A variable declared by the scenario (data-model §3.5). */
export interface ScenarioVariable {
  id: string
  type: string
  scope?: string
  /** Its readable name on the Adventure Sheet. */
  name?: LocalizedText
  /** A Story Flag of the book, shown at the top of the Adventure Sheet. */
  storyFlag?: boolean
  default?: boolean | number | string | null
}

export interface ScenarioNode {
  id: string
  type: string
  name?: LocalizedText
  title?: LocalizedText
  lootLevel?: string
  map?: BoardMap
  setup?: { adventurersStart?: string }
  diagrams?: Diagram[]
  specialRules?: SpecialRule[]
  /** Curiously Hidden Rules; `partOf`: the A or B of another one. */
  hiddenRules?: { id: string; name?: LocalizedText; text?: LocalizedText; partOf?: string; byHand?: boolean }[]
  /** What the GM does by hand in this step. */
  gmNote?: LocalizedText
  tokens: Record<string, TokenRule>
  endConditions: EndCondition[]
  page?: number
  /** The chapter of a campaign folder. */
  chapter?: string
  /** Story Round (rulebook p. 13). */
  store?: Store
  sideQuests?: StoryExit[]
  ventureForth?: StoryExit[]
  bountyDifficulty?: number
  /** The Espers an opponent may summon (rulebook p. 76). */
  encounterEspers?: { ref: string; summoner?: string }[]
  /** Achievements of an encounter (rulebook p. 17). */
  achievements?: { id: string; name: LocalizedText; condition?: LocalizedText; hiddenText?: LocalizedText }[]
}

/** The Store of a Story Round: non-unique cards of these tiers/types, unlocked upgrades, random Unique Items. */
export interface Store {
  items: { tiers: string[]; types: string[] }[]
  upgrades?: boolean
  unique?: { tier: string; count: number }
}

export interface StoryExit {
  id?: string
  label?: LocalizedText
  node: string
  page?: number
}

export interface TokenRule {
  /** One activation mode, or several (the first is the GM's default). */
  mode?: string | string[]
  activation?: LocalizedText
  /** Printed in the booklet even with nothing hidden. */
  listed?: boolean
  events: string[]
}

export interface EndCondition {
  id: string
  kind: string
  active?: boolean
  /** Added later, but printed in the clear by the book. */
  visible?: boolean
  text?: LocalizedText
  reward?: LocalizedText
  next?: string
}

/** Coordinates in squares, x to the east and y to the south, origin at the top-left corner. */
export interface BoardMap {
  northArrow?: number
  tiles: MapTile[]
  /** Tiles already laid that this diagram takes away. */
  removeTiles?: string[]
  tokens: MapToken[]
  zones: Zone[]
  currents: Current[]
  elevation: ElevationArea[]
  /** Fog of war: areas hidden until revealed. */
  areas: FogArea[]
}

export interface FogArea {
  id: string
  revealedAtStart?: boolean
  name?: LocalizedText
}

/** Rotation: degrees clockwise from the tile's own orientation (number at the bottom right). */
export interface MapTile {
  ref: string
  x: number
  y: number
  rotation?: number | null
  /** Fog area of the tile. */
  area?: string
  /** Not played on (a board kept from the encounter before): greyed. */
  masked?: boolean
}

export interface MapToken {
  id: string
  type: string
  color?: string
  /** The picture shown, when not its type's (a variant). */
  image?: string
  /** The number printed on it when it stands for a figure: drawn like a figure's base (red ring, number). */
  number?: number
  /** How its picture is turned, in degrees (w, h: the turned footprint); told by the footprint when absent. */
  rotation?: number
  x: number
  y: number
  w?: number
  h?: number
  area?: string
}

export interface Zone {
  id: string
  kind?: string
  rect: { x: number; y: number; w: number; h: number }
}

export interface Current {
  rect?: { x: number; y: number; w: number; h: number }
  tile?: string
  direction?: string
  strength: number
  /** Its arrows are printed on the tiles or the water tokens: nothing drawn over them. */
  printed?: boolean
  note?: LocalizedText
}

export interface ElevationArea {
  level: number
  rect: { x: number; y: number; w: number; h: number }
  note?: LocalizedText
}

export interface Diagram {
  id: string
  label?: LocalizedText
  page?: number
  map?: BoardMap
}

export interface SpecialRule {
  id: string
  name: LocalizedText
  text: LocalizedText
}
