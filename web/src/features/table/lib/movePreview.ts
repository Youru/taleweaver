import { computed, ref, watch, type Ref } from 'vue'
import { readBoard, reachable } from '@/features/ai'
import { useAdventurers, useDisciplines, useItems, type Combatant } from '@/features/catalog'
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

/** What the GM set for a figure this turn: kept when it is selected again. */
interface Settings {
  extraSp: number
  bonus: number
  flight?: boolean
}
/**
 * The turn in progress, where each figure stood when it began, and what the GM set for it: the range is measured from
 * there until the next turn, not again after each move (a figure moved by hand keeps the range it had).
 */
const turn = ref('')
const starts = new Map<string, { x: number; y: number }>()
const settings = ref(new Map<string, Settings>())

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
  // A new turn (or encounter): every figure starts from where it stands, with what its cards say
  watch(
    () => {
      const e = input.encounter.value
      return `${e.initiativeTrack.join(',')}|${e.round}|${e.currentTurn}`
    },
    (now) => {
      if (now === turn.value) return
      turn.value = now
      starts.clear()
      for (const f of input.layout.value.figures) starts.set(f.id, { x: f.x, y: f.y })
      settings.value = new Map()
    },
    { immediate: true },
  )
  /** Where the selected figure began the turn (one that came during it: where it was first seen). */
  const start = computed(() => {
    const f = figure.value
    if (!f) return undefined
    // Laying out the encounter: no turn yet, the range follows the figure
    if (!input.encounter.value.round) return { x: f.x, y: f.y }
    if (!starts.has(f.id)) starts.set(f.id, { x: f.x, y: f.y })
    return starts.get(f.id)
  })
  /** It has left its square this turn: the SP spent stays as it was. */
  const moved = computed(
    () => !!figure.value && !!start.value && (start.value.x !== figure.value.x || start.value.y !== figure.value.y),
  )
  const own = computed(() => (figure.value && settings.value.get(figure.value.id)) || { extraSp: 0, bonus: 0 })
  function set(change: Partial<Settings>) {
    const id = figure.value?.id
    if (!id) return
    settings.value = new Map(settings.value).set(id, { ...own.value, ...change })
  }
  const extraSp = computed({ get: () => own.value.extraSp, set: (v: number) => set({ extraSp: v ?? 0 }) })
  const bonus = computed({ get: () => own.value.bonus, set: (v: number) => set({ bonus: v ?? 0 }) })
  const flight = computed({ get: () => own.value.flight, set: (v: boolean | undefined) => set({ flight: v }) })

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
  // The SP already spent on this move still counts once taken from the sheet
  const spLeft = computed(() => (member.value ? Math.max(extraSp.value, (member.value.stamina ?? 0) - 1) : 0))
  const flying = computed(() => flight.value ?? base.value?.flight ?? false)
  const total = computed(() => (base.value ? Math.max(0, base.value.value + bonus.value) : 0))
  const withSp = computed(() => total.value + 2 * extraSp.value)

  const cells = computed<ReachCell[]>(() => {
    const f = figure.value
    if (!shown.value || !f || !base.value) return []
    const board = readBoard(input.layout.value, input.encounter.value)
    const found = board.figures.find((b) => b.id === f.id)
    if (!found) return []
    // Measured from where it began the turn
    const mover = { ...found, position: start.value ?? found.position }
    return reachable(board, mover, withSp.value, { flight: flying.value })
      .filter((r) => r.cost > 0)
      .map((r) => ({ ...r.at, size: f.size, cost: r.cost, extra: r.cost > total.value }))
  })

  return {
    shown,
    moved,
    extraSp,
    bonus,
    flight: flying,
    setFlight: (v: boolean) => (flight.value = v),
    figure,
    member,
    base,
    spLeft,
    total,
    withSp,
    cells,
  }
}
