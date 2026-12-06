import { computed, type MaybeRefOrGetter, toValue } from 'vue'
import type { Combatant } from '@/features/catalog'
import type { Cell, EncounterState, LogEntry, Prompt } from '@/features/games'
import type { BoardLayout } from '@/features/table'
import { parseCondition, suggest, type Suggestion } from './conditions'
import { key, printedTerrain, terrainOf, type Board, type BoardFigure, type Terrain } from './grid'
import { planTurn, type Advice } from './instructions'
import { isOpen, strikesOfTurn } from './strikes'
import { seenTokens, type SeenToken } from './totems'

/** What the table shows of the AI's plan: where the acting figure should go, and whom it targets. */
export interface TableHint {
  moves: { figure: string; from: Cell; to: Cell; size: number }[]
  targets: string[]
}

/** A combatant's maximum HP: the scenario's, else its card's. */
function healthOf(c: EncounterState['combatants'][number], cards?: Map<string, Combatant>): number | undefined {
  const value = c.health ?? c.stats?.health ?? cards?.get(c.card)?.stats?.health
  return typeof value === 'number' ? value : undefined
}

/** The board as the AI helper reads it, from what the table draws. */
export function readBoard(
  layout: BoardLayout,
  encounter: EncounterState,
  /** The Combatant Cards, by id: their names and Tags, for the conditions that name a figure or a Type. */
  cards?: Map<string, Combatant>,
): Board {
  const squares = new Set<string>()
  for (const tile of layout.tiles)
    if (!tile.hidden)
      for (let x = tile.x; x < tile.x + tile.w; x++)
        for (let y = tile.y; y < tile.y + tile.h; y++) squares.add(key({ x, y }))
  const track = encounter.initiativeTrack
  // Only figures standing on a revealed tile: not those dropped off the tiles.
  const figures = layout.figures
    .filter((f) => squares.has(key({ x: f.x, y: f.y })))
    .map((f): BoardFigure => {
      const combatant = encounter.combatants.find((c) => c.instance === f.id)
      const ally = encounter.allies?.find((a) => !a.defeated && `ally:${a.id}` === f.id)
      const places = combatant
        ? combatant.initiativeCards.map((card) => track.indexOf(card)).filter((i) => i >= 0)
        : [track.indexOf(ally?.trackCard ?? f.id)].filter((i) => i >= 0)
      return {
        id: f.id,
        name: f.name,
        side: combatant?.side === 'players' ? 'adventurer' : (combatant?.side ?? f.kind),
        position: { x: f.x, y: f.y },
        size: f.size,
        damage: combatant?.damage ?? ally?.damage ?? 0,
        initiative: places.length ? Math.min(...places) : track.length,
        effects: combatant
          ? combatant.effects
          : (ally?.effects ?? encounter.adventurers.find((a) => `adventurer:${a.name}` === f.id)?.effects ?? []),
        tokens: combatant?.abilityTokens ?? ally?.abilityTokens ?? undefined,
        card: combatant ? cards?.get(combatant.card)?.name.en : undefined,
        tags: combatant ? cards?.get(combatant.card)?.tags : undefined,
        health: combatant ? healthOf(combatant, cards) : undefined,
      }
    })
  // The Terrain printed on the tiles in view, then the Terrain tokens laid over it: what they cover
  // changes movement and Line of Sight
  const terrain = new Map<string, Terrain>()
  const tokens: { kind: string; at: Cell; color?: string }[] = []
  for (const tile of layout.tiles)
    if (!tile.hidden) for (const [at, type] of printedTerrain(tile)) terrain.set(at, type)
  for (const token of layout.tokens) {
    const type = terrainOf(token.type)
    // Miasma, Tentacle, Objective…: the AI conditions that count them
    // "itlum-deposit-long" → itlum-deposit; the colour from the key ("objective:red")
    const kind = type
      ? undefined
      : (token.type?.split('/').pop() ?? token.key.split(':')[0])?.replace(/-(long|large|3x1)$/, '')
    const color = token.key.split(':')[1]
    for (let x = token.x; x < token.x + token.w; x++)
      for (let y = token.y; y < token.y + token.h; y++)
        if (type) terrain.set(key({ x, y }), type)
        else if (kind) tokens.push({ kind, at: { x, y }, ...(color && { color }) })
  }
  // Elevation printed on the tiles, then the scenario's Elevation areas (worked out with the layout)
  const elevation = new Map(layout.levels)
  return { squares, figures, terrain, elevation, tokens }
}

/**
 * Whether the figure was already given this step's instructions this Encounter (the log since the encounter
 * began); undefined when the step is not known.
 */
export function abilityUsed(
  log: LogEntry[],
  instance: string,
  step: { instructions: { text: { en?: string } }[] } | undefined,
): boolean | undefined {
  const first = step?.instructions[0]?.text.en
  if (!first) return undefined
  let start = log.length - 1
  while (start >= 0 && log[start]?.code !== 'encounter') start--
  return log
    .slice(start + 1)
    .some((e) => e.code === 'aiInstruction' && e.args?.instance === instance && e.text?.en === first)
}

/**
 * Where each figure stood when its AI instructions came: the plan is measured from there, so that
 * it does not change once the GM has moved the figure. Kept in the tab's storage: a reload keeps them.
 */
const startsKey = 'taleweaver.aiStarts'
const starts = {
  read(): Record<string, Cell> {
    try {
      return JSON.parse(sessionStorage.getItem(startsKey) ?? '{}') as Record<string, Cell>
    } catch {
      return {}
    }
  },
  get(key: string): Cell | undefined {
    return this.read()[key]
  },
  set(key: string, cell: Cell) {
    const all = this.read()
    if (all[key]) return
    // Only the last few turns matter
    const kept = Object.fromEntries(Object.entries(all).slice(-50))
    try {
      sessionStorage.setItem(startsKey, JSON.stringify({ ...kept, [key]: cell }))
    } catch {
      // Storage refused: the plan is measured from where the figure stands
    }
  },
}

/**
 * The AI helper: answers the pending AI condition from the positions on the table, and works out the
 * targets and moves of the instructions given this turn, with the Terrain (printed and tokens), the
 * Elevation and Line of Sight. It only suggests: the GM still answers and
 * moves the figures.
 */
export function useAiAdvice(
  game: MaybeRefOrGetter<string>,
  layout: MaybeRefOrGetter<BoardLayout | undefined>,
  encounter: MaybeRefOrGetter<EncounterState | undefined>,
  cards: MaybeRefOrGetter<Map<string, Combatant>>,
  log: MaybeRefOrGetter<LogEntry[]>,
  prompt: MaybeRefOrGetter<Prompt | undefined>,
  /** The scenario's rule of each token (how it activates), by key. */
  tokenRules?: MaybeRefOrGetter<Record<string, { mode?: string | string[] }> | undefined>,
) {
  const board = computed(() => {
    const l = toValue(layout)
    const e = toValue(encounter)
    return l && e ? readBoard(l, e, toValue(cards)) : undefined
  })

  function movementOf(instance: string): number | undefined {
    const card = toValue(encounter)?.combatants.find((c) => c.instance === instance)?.card
    const movement = card ? toValue(cards).get(card)?.stats?.movement : undefined
    return typeof movement === 'number' ? movement : undefined
  }

  const condition = computed<Suggestion | undefined>(() => {
    const p = toValue(prompt)
    const b = board.value
    if (p?.kind !== 'aiCondition' || !p.instance || !b) return undefined
    const text = p.question?.en ?? Object.values(p.question ?? {})[0]
    const parsed = text ? parseCondition(text) : undefined
    const acting = b.figures.find((f) => f.id === p.instance)
    if (!parsed || !acting) return undefined
    return suggest(parsed, b, acting, movementOf(acting.id), {
      abilityUsed: abilityUsed(toValue(log), acting.id, stepOf(p.instance, text!)),
    })
  })

  /** The step of the card whose condition is this question. */
  function stepOf(instance: string, question: string) {
    const card = toValue(encounter)?.combatants.find((c) => c.instance === instance)?.card
    return (card ? toValue(cards).get(card)?.aiSteps : undefined)?.find((s) => s.condition?.text?.en === question)
  }

  const strikes = computed(() => strikesOfTurn(toValue(log)))

  /** The advice for each AI instruction of the current turn, by log entry. */
  const advice = computed(() => {
    const result = new Map<LogEntry, Advice[]>()
    const b = board.value
    const entries = toValue(log)
    if (!b) return result
    let start = entries.length - 1
    while (start >= 0 && entries[start]?.code !== 'turn') start--
    // One run of instructions per figure (a group's figures play one after the other).
    const runs = new Map<string, { first: number; entries: LogEntry[] }>()
    entries.forEach((entry, index) => {
      if (index <= start || entry.code !== 'aiInstruction' || !entry.args?.instance) return
      const run = runs.get(entry.args.instance) ?? { first: index, entries: [] }
      run.entries.push(entry)
      runs.set(entry.args.instance, run)
    })
    for (const [instance, run] of runs) {
      const acting = b.figures.find((f) => f.id === instance)
      if (!acting) continue
      const startKey = `${toValue(game)}|${instance}|${run.first}`
      const from = starts.get(startKey) ?? acting.position
      starts.set(startKey, from)
      const plan = planTurn(
        run.entries.map((e) => e.text?.en ?? ''),
        {
          board: b,
          acting: { ...acting, position: from },
          movement: movementOf(instance),
          struck: run.entries.map((e) => strikes.value.filter((s) => s.entry === e).map((s) => s.done.at(-1))),
        },
      )
      run.entries.forEach((entry, i) => result.set(entry, plan[i] ?? []))
    }
    return result
  })

  /**
   * The plan drawn on the table: the moves still to play this turn (the figure is not there yet),
   * and the targets of the last figure given instructions.
   */
  const hint = computed<TableHint | undefined>(() => {
    const figures = board.value?.figures ?? []
    const moves: TableHint['moves'] = []
    let targets: string[] = []
    let last: string | undefined
    for (const [entry, list] of advice.value) {
      const figure = figures.find((f) => f.id === entry.args?.instance)
      if (!figure) continue
      if (figure.id !== last) targets = []
      last = figure.id
      const asked = strikes.value.filter((s) => s.entry === entry)
      let part = 0
      for (const a of list) {
        const there = a.kind === 'move' && a.to.x === figure.position.x && a.to.y === figure.position.y
        const mover = a.kind === 'move' && a.mover ? figures.find((f) => f.id === a.mover!.id) : undefined
        if (mover && a.kind === 'move') {
          if (a.to.x !== mover.position.x || a.to.y !== mover.position.y)
            moves.push({ figure: mover.id, from: a.from, to: a.to, size: mover.size })
        } else if (a.kind === 'move' && !there)
          moves.push({ figure: figure.id, from: a.from, to: a.to, size: figure.size })
        if (a.kind === 'attack') {
          const strike = asked[part++]
          const ids = (a.each ? a.candidates : a.target ? [a.target] : []).map((c) => c.id)
          targets.push(...ids.filter((id) => !strike || isOpen(strike, id)))
        }
      }
    }
    return moves.length || targets.length ? { moves, targets } : undefined
  })

  /** Totems an adventurer sees: they activate at once (p. 14); the GM confirms. */
  const seen = computed<SeenToken[]>(() => {
    const b = board.value
    const l = toValue(layout)
    if (!b || !l) return []
    const rules = toValue(tokenRules)
    return seenTokens(b, l, (key) => rules?.[key]?.mode)
  })

  return { condition, advice, hint, seen }
}
