import type { Scenario, ScenarioNode } from '@/features/scenarios'
import { pick, type Language, type LocalizedText } from '@/shared/lib/localized'
import type { SheetFile } from '../api/preparation'
import type { AdventurerState, OwnedItem } from '../api/types'

/** A step as the book names it: its title, an encounter's name, else its id. */
export function stepName(node: ScenarioNode, language: Language): string {
  return pick(node.title, language) || pick(node.name, language) || node.id
}

/** The steps printed on a page of the book: several share one page (midway-start-spec §2). */
export function stepsOnPage(nodes: readonly ScenarioNode[], page: number | null | undefined): ScenarioNode[] {
  return page == null ? [] : nodes.filter((n) => n.page === page)
}

export interface ChapterSteps {
  id: string
  title?: LocalizedText
  steps: ScenarioNode[]
}

/** Every step by chapter, in the order of the book; a single-file scenario is one chapter. */
export function stepsByChapter(scenario: Pick<Scenario, 'nodes' | 'chapters'>): ChapterSteps[] {
  const byPage = (a: ScenarioNode, b: ScenarioNode) => (a.page ?? Infinity) - (b.page ?? Infinity)
  const chapters = scenario.chapters ?? []
  const groups: ChapterSteps[] = chapters.map((c) => ({
    id: c.id,
    title: c.title,
    steps: scenario.nodes.filter((n) => n.chapter === c.id).sort(byPage),
  }))
  const rest = scenario.nodes.filter((n) => !chapters.some((c) => c.id === n.chapter)).sort(byPage)
  if (rest.length) groups.push({ id: '', steps: rest })
  return groups.filter((g) => g.steps.length)
}

/** The sheet in the text of a save or of an Act's export, the history left out; null: another kind of file. */
export function sheetFile(text: string): SheetFile | null {
  try {
    const file = JSON.parse(text) as { scenario?: unknown; campaign?: unknown; state?: { campaign?: unknown } } | null
    const campaign = file?.campaign ?? file?.state?.campaign
    return typeof file?.scenario === 'string' && campaign ? { scenario: file.scenario, campaign } : null
  } catch {
    return null
  }
}

/** The XP left on the sheet: the engine keeps what was earned, the Disciplines cost the rest. */
export function unspentXp(adventurer: AdventurerState): number {
  return adventurer.xp - (adventurer.disciplines ?? []).reduce((sum, d) => sum + d.xp, 0)
}

/** The catalogue ids of a list of cards, those still to draw left out. */
export function itemIds(items: readonly OwnedItem[] | null | undefined): string[] {
  return (items ?? []).flatMap((i) => (i.item ? [i.item] : []))
}

export interface ChapterCards {
  chapter: string
  title?: LocalizedText
  cards: string[]
}

/** Every "revealHiddenCard" written in a step, as "size:code". */
function revealedIn(value: unknown, found: Set<string>) {
  if (Array.isArray(value)) value.forEach((v) => revealedIn(v, found))
  else if (value && typeof value === 'object') {
    const action = value as Record<string, unknown>
    if (action.do === 'revealHiddenCard' && action.size && action.code) found.add(`${action.size}:${action.code}`)
    Object.values(action).forEach((v) => revealedIn(v, found))
  }
}

/** The Hidden Cards the scenario may reveal, by chapter in the book's order (empty ones kept); each card under its first chapter. */
export function hiddenCardsByChapter(scenario: Pick<Scenario, 'nodes' | 'chapters'>): ChapterCards[] {
  const seen = new Set<string>()
  return stepsByChapter(scenario).map((group) => {
    const found = new Set<string>()
    group.steps.forEach((node) => revealedIn(node, found))
    const cards = [...found]
      .filter((c) => !seen.has(c))
      .sort((a, b) => a.localeCompare(b, undefined, { numeric: true }))
    cards.forEach((c) => seen.add(c))
    return { chapter: group.id, title: group.title, cards }
  })
}

/**
 * The cards revealed before the entry's chapter: a starting point, never sure, as the steps branch
 * (midway-start-spec §3.2).
 */
export function cardsBefore(groups: readonly ChapterCards[], chapter: string | undefined): string[] {
  const index = groups.findIndex((g) => g.chapter === chapter)
  return (index < 0 ? [] : groups.slice(0, index)).flatMap((g) => g.cards)
}
