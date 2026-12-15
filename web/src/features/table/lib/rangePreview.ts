import { computed, ref, type Ref } from 'vue'
import { rangedTargets, readBoard, type RangedTarget } from '@/features/ai'
import { useItems, type CatalogItem } from '@/features/catalog'
import type { AdventurerState, EncounterState } from '@/features/games'
import type { BoardLayout, Selection } from './layout'

/** A Ranged Weapon an adventurer carries, and the Range printed on it (rulebook p. 43). */
export interface RangedWeapon {
  item: string
  range: number
}

/**
 * The adventurer's Ranged Weapons, longest Range first. A Melee/Ranged Weapon takes the type and Range of the
 * Weapon it is paired with: it adds none of its own. Abilities that change the Range are left to the GM.
 */
export function rangedWeapons(
  adventurer: AdventurerState | undefined,
  catalog: CatalogItem[] | undefined,
): RangedWeapon[] {
  return (adventurer?.equipped ?? [])
    .flatMap((owned) => {
      const item = owned.item ? catalog?.find((i) => i.id === owned.item) : undefined
      if (!item) return []
      const stats = (owned.flipped ? item.backSide?.stats : undefined) ?? item.stats
      return stats?.attack === 'ranged' && typeof stats.range === 'number'
        ? [{ item: item.id, range: stats.range }]
        : []
    })
    .sort((a, b) => b.range - a.range)
}

/** Off until the GM asks: shared by the board (which rings the targets) and the selection panel. */
const shown = ref(false)

/**
 * The opponents the selected adventurer may target with a Ranged Attack from where they stand: within the
 * longest Range they carry, with Line of Sight. A suggestion: the GM checks it on the table.
 */
export function useRangePreview(input: {
  layout: Ref<BoardLayout>
  encounter: Ref<EncounterState>
  selected: Ref<Selection | null>
  party: Ref<AdventurerState[] | undefined>
}) {
  const items = useItems()
  const member = computed(() => {
    const s = input.selected.value
    if (s?.kind !== 'figure' || !s.id.startsWith('adventurer:')) return undefined
    return input.party.value?.find((a) => a.name === s.id.slice('adventurer:'.length))
  })
  const weapons = computed(() => rangedWeapons(member.value, items.data.value))
  const reach = computed(() => weapons.value[0]?.range)
  const targets = computed<RangedTarget[]>(() => {
    const s = input.selected.value
    if (!shown.value || reach.value === undefined || s?.kind !== 'figure') return []
    const opponents = new Set(
      input.encounter.value.combatants.filter((c) => !c.defeated && c.side !== 'players').map((c) => c.instance),
    )
    const board = readBoard(input.layout.value, input.encounter.value)
    return rangedTargets(board, s.id, reach.value, (f) => opponents.has(f.id))
  })
  return { shown, weapons, reach, targets }
}
