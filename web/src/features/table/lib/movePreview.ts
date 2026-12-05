import { computed, ref, watch, type Ref } from 'vue'
import { readBoard, reachable } from '@/features/ai'
import {
  useAdventurers,
  useDisciplines,
  useItems,
  type Combatant,
} from '@/features/catalog'
import { adventurerMovement, type AdventurerState, type EncounterState, type MovementPart } from '@/features/games'
import { pick } from '@/shared/lib/localized'
import type { BoardLayout, Selection } from './layout'

/** A square of the movement preview: `extra` when it needs SP spent beyond the Move Action. */
export interface ReachCell {
  x: number
  y: number
  size: number
  cost: number
  extra: boolean
}

/**
 * The squares the selected figure may end its Move Action on (rulebook p. 41): its Movement Value with
 * what changes it (equipment, disciplines, HEAVY), the SP the GM chooses to spend (+2 each, adventurers
 * only), a free bonus or penalty for what the app does not read (an Ability, an effect), and FLIGHT.
 * A suggestion drawn over the board: the GM checks it on the table.
 */
/**
 * Shared by the board (which draws the squares) and the selection panel (which holds the controls),
 * wherever the page puts it. As in tactics games, the range shows as soon as a figure is selected.
 */
const shown = ref(true)
const extraSp = ref(0)
const bonus = ref(0)
const flight = ref<boolean>()

export function useMovePreview(input: {
  layout: Ref<BoardLayout>
  encounter: Ref<EncounterState>
  selected: Ref<Selection | null>
  cards: Ref<Map<string, Combatant>>
  party: Ref<AdventurerState[] | undefined>
}) {
  const adventurers = useAdventurers()
  const items = useItems()
  const disciplines = useDisciplines()

  const figure = computed(() => {
    const s = input.selected.value
    return s?.kind === 'figure' ? input.layout.value.figures.find((f) => f.id === s.id) : undefined
  })
  // Another figure: start over from what its cards say
  watch(
    () => figure.value?.id,
    () => {
      extraSp.value = 0
      bonus.value = 0
      flight.value = undefined
    },
  )

  const member = computed(() => {
    const id = figure.value?.id
    return id?.startsWith('adventurer:')
      ? input.party.value?.find((a) => a.name === id.slice('adventurer:'.length))
      : undefined
  })

  /** The Movement Value as printed and carried, and where it comes from. */
  const base = computed<{ value: number; parts: MovementPart[]; flight: boolean } | undefined>(() => {
    const f = figure.value
    if (!f) return undefined
    if (f.id.startsWith('adventurer:')) {
      const name = f.id.slice('adventurer:'.length)
      const card = adventurers.data.value?.find((c) => pick(c.name, 'en') === name || c.id === name)
      if (!member.value) return undefined
      const m = adventurerMovement(member.value, card, items.data.value, disciplines.data.value)
      return m && { value: m.total, parts: m.parts, flight: m.flight }
    }
    const combatant = input.encounter.value.combatants.find((c) => c.instance === f.id)
    const ally = input.encounter.value.allies?.find((a) => `ally:${a.id}` === f.id)
    const card = input.cards.value.get(combatant?.card ?? ally?.card ?? '')
    const value = card?.stats?.movement
    if (typeof value !== 'number') return undefined
    return { value, parts: [{ source: 'card', value }], flight: !!card?.tags?.includes('FLIGHT') }
  })

  /** SP the adventurer may still spend beyond the 1 SP of the Move Action. */
  const spLeft = computed(() => (member.value ? Math.max(0, (member.value.stamina ?? 0) - 1) : 0))
  const flying = computed(() => flight.value ?? base.value?.flight ?? false)
  const total = computed(() => (base.value ? Math.max(0, base.value.value + bonus.value) : 0))
  const withSp = computed(() => total.value + 2 * extraSp.value)

  const cells = computed<ReachCell[]>(() => {
    const f = figure.value
    if (!shown.value || !f || !base.value) return []
    const board = readBoard(input.layout.value, input.encounter.value)
    const mover = board.figures.find((b) => b.id === f.id)
    if (!mover) return []
    return reachable(board, mover, withSp.value, { flight: flying.value })
      .filter((r) => r.cost > 0)
      .map((r) => ({ ...r.at, size: f.size, cost: r.cost, extra: r.cost > total.value }))
  })

  return { shown, extraSp, bonus, flight: flying, setFlight: (v: boolean) => (flight.value = v), figure, member, base, spLeft, total, withSp, cells }
}
