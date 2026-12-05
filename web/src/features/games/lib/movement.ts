import type { CatalogAdventurer, CatalogDiscipline, CatalogItem } from '@/features/catalog'
import type { AdventurerState } from '../api/types'

/** Where an adventurer's Movement Value comes from: the card, then what changes it. */
export interface MovementPart {
  source: 'card' | 'item' | 'discipline' | 'heavy'
  /** Catalogue id of the item or discipline (none for the card and HEAVY). */
  id?: string
  value: number
}

/**
 * An adventurer's Movement Value with what they carry (rulebook p. 41, 93): the card's, the equipped
 * cards' Movement icon (face up), the passive Movement of the disciplines learnt (not Flipped), and -1
 * per equipped card with HEAVY. Also says whether they have FLIGHT from an equipped card.
 */
export function adventurerMovement(
  adventurer: Pick<AdventurerState, 'equipped' | 'disciplines' | 'flippedCards'>,
  card: Pick<CatalogAdventurer, 'movement'> | undefined,
  items: CatalogItem[] | undefined,
  disciplines: CatalogDiscipline[] | undefined,
): { total: number; parts: MovementPart[]; heavy: number; flight: boolean } | undefined {
  if (!card) return undefined
  const parts: MovementPart[] = [{ source: 'card', value: card.movement }]
  let heavy = 0
  let flight = false
  for (const owned of adventurer.equipped ?? []) {
    const item = items?.find((i) => i.id === owned.item)
    if (!item) continue
    const back = owned.flipped && item.backSide
    const tags = back && item.backSide!.tags.length ? item.backSide!.tags : item.tags
    const stats = back ? item.backSide!.stats : item.stats
    if (stats?.movement) parts.push({ source: 'item', id: item.id, value: stats.movement })
    if (tags.includes('HEAVY')) heavy++
    if (tags.includes('FLIGHT')) flight = true
  }
  for (const d of adventurer.disciplines ?? []) {
    if (adventurer.flippedCards?.includes(d.id)) continue
    const value = disciplines?.find((c) => c.id === d.id)?.movement
    if (value) parts.push({ source: 'discipline', id: d.id, value })
  }
  if (heavy) parts.push({ source: 'heavy', value: -heavy })
  return { total: parts.reduce((sum, p) => sum + p.value, 0), parts, heavy, flight }
}
