import { toValue, watchEffect, type MaybeRefOrGetter } from 'vue'
import { storeToRefs } from 'pinia'
import type { Combatant } from '@/features/catalog'
import { nameFigures } from '@/shared/lib/figureNames'
import { pick, type Language } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import type { EncounterState } from '../api/types'
import { shortId } from './ids'

/** Each combatant by its card's name and the number on its base, and its Initiative Card by the names it moves. */
export function namesOf(
  encounter: Pick<EncounterState, 'combatants'>,
  cards: Map<string, Combatant>,
  language: Language,
): [string, string][] {
  const found: [string, string][] = []
  const taken = new Set<string>()
  const byInitiative = new Map<string, Set<string>>()
  for (const c of encounter.combatants) {
    const name = pick(c.name ?? cards.get(c.card)?.name, language)
    if (!name) continue
    const own = /-(\d+)$/.exec(c.instance)?.[1]
    let label = c.number > 0 ? `${name} ${c.number}` : name
    // Two cards of one name with the same number (a Variation): the engine's own count tells them apart
    if (taken.has(label)) label = own && own !== String(c.number) ? `${name} ${own}` : `${label} (${c.family})`
    taken.add(label)
    found.push([c.instance, label])
    for (const card of c.initiativeCards) {
      byInitiative.set(card, (byInitiative.get(card) ?? new Set()).add(name))
    }
  }
  for (const [card, group] of byInitiative) {
    // "cave-sickle-1-3": the card that moves the figures 1 to 3
    const figures = /-(\d+(?:-\d+)?)$/.exec(shortId(card))?.[1]
    found.push([shortId(card), [...group].join(', ') + (figures ? ` (${figures})` : '')])
  }
  return found
}

export function useFigureNames(
  encounter: MaybeRefOrGetter<EncounterState | undefined>,
  cards: MaybeRefOrGetter<Map<string, Combatant>>,
) {
  const { language } = storeToRefs(usePreferences())
  watchEffect(() => {
    const now = toValue(encounter)
    const known = toValue(cards)
    if (now) nameFigures(namesOf(now, known, language.value))
    nameFigures([...known].map(([id, card]) => [id, pick(card.name, language.value)] as const))
  })
}
