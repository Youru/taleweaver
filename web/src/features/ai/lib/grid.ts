import type { Cell } from '@/features/games'

/**
 * The board as the AI helper sees it: the squares of the tiles in view, their Terrain (printed on the
 * tiles, surveyed by eye, then the Terrain tokens laid on them), their Elevation and the figures.
 * Every answer stays a suggestion the GM checks on the table.
 */
export interface Board {
  /** "x,y" of every square of a revealed tile. */
  squares: Set<string>
  figures: BoardFigure[]
  /** Terrain of the board (printed, then tokens), by "x,y". */
  terrain?: Map<string, Terrain>
  /** Elevation of the board (printed on the tiles, then the scenario's areas), by "x,y"; 1 when absent. */
  elevation?: Map<string, number>
  /** Tokens on the board other than Terrain, one per square covered: kind is the end of the catalogue id ("miasma"). */
  tokens?: { kind: string; at: Cell; color?: string }[]
}

/** The Terrain types that change movement or Line of Sight (rulebook p. 21). */
export type Terrain = 'obstructing' | 'hindering' | 'water' | 'muck' | 'dangerous'

/** The Terrain of a token, from its catalogue type ("um1:token/terrain/obstructing-long" → obstructing). */
export function terrainOf(type: string | undefined): Terrain | undefined {
  if (!type?.includes(':token/terrain/')) return undefined
  // A Passage ("obstructing-passage"): a corridor walked through, its rock only on its sides: Normal Terrain
  if (type.includes('passage')) return undefined
  return (['obstructing', 'hindering', 'water', 'muck', 'dangerous'] as const).find((t) => type.includes(t))
}

const PRINTED: Record<string, Terrain> = {
  h: 'hindering',
  w: 'water',
  m: 'muck',
  o: 'obstructing',
  d: 'dangerous',
}

/**
 * Where a square of a `w`×`h` side lands, from the top-left corner of the turned footprint, once the
 * tile is turned clockwise by `rotation` degrees.
 */
export function rotate(x: number, y: number, rotation: number, w = 6, h = w): Cell {
  switch ((((Math.round(rotation / 90) % 4) + 4) % 4) as 0 | 1 | 2 | 3) {
    case 1:
      return { x: h - 1 - y, y: x }
    case 2:
      return { x: w - 1 - x, y: h - 1 - y }
    case 3:
      return { x: y, y: w - 1 - x }
    default:
      return { x, y }
  }
}

/**
 * The Terrain printed on a laid tile, by "x,y" of the board: `rows` is the survey of the side, tile
 * not rotated (". h w m o d s", one letter a square). Special squares carry no Terrain here.
 */
export function printedTerrain(tile: { x: number; y: number; rotation: number; printed?: string[] }) {
  const terrain = new Map<string, Terrain>()
  const rows = tile.printed ?? []
  rows.forEach((row, y) =>
    [...row].forEach((letter, x) => {
      const type = PRINTED[letter]
      if (!type) return
      const at = rotate(x, y, tile.rotation, rows[0]?.length ?? rows.length, rows.length)
      terrain.set(key({ x: tile.x + at.x, y: tile.y + at.y }), type)
    }),
  )
  return terrain
}

/** The Elevation printed on a laid tile, by "x,y" of the board: `rows` of digits, tile not rotated. */
export function printedElevation(tile: { x: number; y: number; rotation: number; elevation?: string[] }) {
  const levels = new Map<string, number>()
  const rows = tile.elevation ?? []
  rows.forEach((row, y) =>
    [...row].forEach((digit, x) => {
      const level = Number(digit)
      if (!level) return
      const at = rotate(x, y, tile.rotation, rows[0]?.length ?? rows.length, rows.length)
      levels.set(key({ x: tile.x + at.x, y: tile.y + at.y }), level)
    }),
  )
  return levels
}

/** Elevation of a square: 1, the lowest, when nothing says otherwise (rulebook p. 22). */
export const levelOf = (board: Board, c: Cell) => board.elevation?.get(key(c)) ?? 1

/**
 * The smallest Elevation change between two figures (for large bases, the most favourable pair of
 * squares).
 */
export function climb(board: Board, a: BoardFigure, b: BoardFigure): number {
  let best = Infinity
  for (const p of footprint(a.position, a.size))
    for (const q of footprint(b.position, b.size))
      best = Math.min(best, Math.abs(levelOf(board, p) - levelOf(board, q)))
  return best
}

/**
 * Whether a Melee Attack with `reach` gets to the target (rulebook p. 22): figures side by side are
 * Adjacent only with an Elevation change of 1 or less, and each change beyond 1 takes 1 off the Reach.
 */
export function inReach(board: Board, a: BoardFigure, b: BoardFigure, reach: number): boolean {
  return between(a, b) <= reach - Math.max(0, climb(board, a, b) - 1)
}

/** adventurer, combatant, or another camp of the scenario. */
export type Side = string

export interface BoardFigure {
  /** Combatant instance, or "adventurer:<name>". */
  id: string
  name: string
  side: Side
  /** Top-left square. */
  position: Cell
  /** 1, or 2 for a 2×2 base. */
  size: number
  /** Damage taken (combatants only: adventurers' sheets are not tracked). */
  damage: number
  /** Place on the Initiative Track: ties go to the figure closer to its front (rulebook p. 62). */
  initiative: number
  /** Effects on the figure, as the GM reported them (catalogue ids: "darkness", "barrier"…). */
  effects?: string[]
  /** The name of its Combatant Card ("Cave Sickle") and the card's Tags ("TYPE:SICKLE"). */
  card?: string
  /** Maximum HP, when known. */
  health?: number
  tags?: string[]
  /** Tokens on its card, by id ("itlum-shard": 2). */
  tokens?: Record<string, number>
}

export const key = (c: Cell) => `${c.x},${c.y}`

/** The squares a figure covers when its top-left square is `at`. */
export function footprint(at: Cell, size: number): Cell[] {
  const cells: Cell[] = []
  for (let dx = 0; dx < size; dx++) for (let dy = 0; dy < size; dy++) cells.push({ x: at.x + dx, y: at.y + dy })
  return cells
}

/** Range between two figures: counted diagonally as well as orthogonally, base to base (rulebook p. 43). */
export function range(a: Cell, aSize: number, b: Cell, bSize: number): number {
  const gapX = Math.max(0, b.x - (a.x + aSize - 1), a.x - (b.x + bSize - 1))
  const gapY = Math.max(0, b.y - (a.y + aSize - 1), a.y - (b.y + bSize - 1))
  return Math.max(gapX, gapY)
}

export const between = (a: BoardFigure, b: BoardFigure) => range(a.position, a.size, b.position, b.size)

/** A square the mover may end on, and what it costs to get there. */
export interface Reach {
  at: Cell
  cost: number
}

/**
 * Where a figure can end its movement (rulebook p. 41): orthogonal steps only, never through an
 * opponent, through an ally but never stopping on it, and leaving an ally's square costs 2.
 * With `flight` (rulebook p. 178): Terrain and other figures are ignored while moving (each step
 * costs 1, Dangerous Terrain may be crossed), but the figure still ends on a free square.
 */
export function reachable(
  board: Board,
  mover: BoardFigure,
  movement: number,
  options: { flight?: boolean } = {},
): Reach[] {
  const flight = !!options.flight
  const owner = new Map<string, BoardFigure>()
  for (const f of board.figures)
    if (f.id !== mover.id) for (const c of footprint(f.position, f.size)) owner.set(key(c), f)

  const terrain = (c: Cell) => board.terrain?.get(key(c))
  // Never into Obstructing Terrain; never into Dangerous Terrain either (ending there, or leaving it, defeats).
  const fits = (at: Cell) =>
    footprint(at, mover.size).every((c) => {
      const t = terrain(c)
      return board.squares.has(key(c)) && t !== 'obstructing' && (flight || t !== 'dangerous')
    })
  const blocked = (at: Cell) =>
    !flight &&
    footprint(at, mover.size).some((c) => {
      const f = owner.get(key(c))
      return !!f && f.side !== mover.side
    })
  const occupied = (at: Cell) => footprint(at, mover.size).some((c) => owner.has(key(c)))
  /**
   * Elevation (rulebook p. 22): up a change of 1 at most, down a change of 2 at most (3 defeats). A
   * large base needs one of its squares to make an allowed step. FLIGHT ignores Elevation (p. 178).
   */
  const climbable = (from: Cell, to: Cell) =>
    flight ||
    footprint(from, mover.size).some((c, i) => {
      const there = footprint(to, mover.size)[i]!
      const change = levelOf(board, there) - levelOf(board, c)
      return change <= 1 && change >= -2
    })
  /** Leaving Hindering or Water Terrain, or an ally's space, costs 2 (these do not stack). */
  const slow = (at: Cell) => footprint(at, mover.size).some((c) => terrain(c) === 'hindering' || terrain(c) === 'water')

  const best = new Map<string, number>([[key(mover.position), 0]])
  const queue: Reach[] = [{ at: mover.position, cost: 0 }]
  while (queue.length) {
    queue.sort((a, b) => a.cost - b.cost)
    const { at, cost } = queue.shift()!
    if (cost > (best.get(key(at)) ?? Infinity)) continue
    const leaving = !flight && (occupied(at) || slow(at)) ? 2 : 1
    for (const [dx, dy] of [
      [1, 0],
      [-1, 0],
      [0, 1],
      [0, -1],
    ] as const) {
      const next = { x: at.x + dx, y: at.y + dy }
      const total = cost + leaving
      if (total > movement || !fits(next) || blocked(next) || !climbable(at, next)) continue
      if (total >= (best.get(key(next)) ?? Infinity)) continue
      best.set(key(next), total)
      queue.push({ at: next, cost: total })
    }
  }
  return [...best.entries()]
    .map(([k, cost]) => {
      const [x, y] = k.split(',').map(Number) as [number, number]
      return { at: { x, y }, cost }
    })
    .filter(
      (r) =>
        r.cost === 0 ||
        (!occupied(r.at) && !(flight && footprint(r.at, mover.size).some((c) => terrain(c) === 'dangerous'))),
    )
}

/** Line of Sight between two figures, and the penalty to the Attack roll it carries. */
export interface Sight {
  clear: boolean
  /** -1 through (or into) Hindering Terrain, -1 through allies; never more than -2 (rulebook p. 43). */
  penalty: number
  /** The viewer stands higher than the target: +1 to its Attack rolls (rulebook p. 22). */
  higher?: boolean
  /** What the penalty comes from. */
  hindering?: boolean
  ally?: boolean
}

/**
 * The squares a line from the centre of `a` to the centre of `b` crosses, in order, `b` excluded.
 * Where it passes exactly through a corner, both squares beside it are given: the players choose
 * which one counts (rulebook p. 42).
 */
export function lineCells(a: Cell, b: Cell): Cell[][] {
  const dx = b.x - a.x
  const dy = b.y - a.y
  const stepX = Math.sign(dx)
  const stepY = Math.sign(dy)
  const deltaX = dx ? 1 / Math.abs(dx) : Infinity
  const deltaY = dy ? 1 / Math.abs(dy) : Infinity
  let nextX = dx ? 0.5 / Math.abs(dx) : Infinity
  let nextY = dy ? 0.5 / Math.abs(dy) : Infinity
  let x = a.x
  let y = a.y
  const steps: Cell[][] = []
  while (x !== b.x || y !== b.y) {
    if (Math.abs(nextX - nextY) < 1e-9) {
      steps.push([
        { x: x + stepX, y },
        { x, y: y + stepY },
      ])
      x += stepX
      y += stepY
      nextX += deltaX
      nextY += deltaY
    } else if (nextX < nextY) {
      x += stepX
      nextX += deltaX
    } else {
      y += stepY
      nextY += deltaY
    }
    if (x !== b.x || y !== b.y) steps.push([{ x, y }])
  }
  return steps
}

/**
 * Line of Sight from `viewer` to `target` (rulebook p. 43): blocked by Obstructing Terrain, by the
 * edges of the tiles and by opponents; allies and Hindering Terrain only give -1 to the Attack roll.
 * Elevation (p. 22): on the same level, the line may cross lower squares but not higher ones; between
 * two levels, it only crosses squares lower than the higher of the two (so the higher figure must
 * stand on the edge), and figures below that level are ignored. With `soi` (Spells), only
 * Obstructing Terrain and the tiles' edges count. For large bases, any pair of squares will do.
 */
export function sight(board: Board, viewer: BoardFigure, target: BoardFigure, soi = false): Sight {
  const owner = new Map<string, BoardFigure>()
  for (const f of board.figures)
    if (f.id !== viewer.id && f.id !== target.id) for (const c of footprint(f.position, f.size)) owner.set(key(c), f)
  const terrain = (c: Cell) => board.terrain?.get(key(c))
  const own = new Set(footprint(viewer.position, viewer.size).map(key))

  /** What a square does to a line between levels `from` and `to`: blocks it, or the penalties it adds. */
  const effect = (c: Cell, from: number, to: number) => {
    if (own.has(key(c))) return { blocks: false, hindering: false, ally: false }
    const level = levelOf(board, c)
    const top = Math.max(from, to)
    const tooHigh = !soi && (from === to ? level > top : level >= top)
    // Between two levels, the figures below the higher one do not count
    const f = from !== to && level < top ? undefined : owner.get(key(c))
    const blocks =
      !board.squares.has(key(c)) || terrain(c) === 'obstructing' || tooHigh || (!soi && !!f && f.side !== viewer.side)
    return {
      blocks,
      hindering: !soi && terrain(c) === 'hindering',
      ally: !soi && !!f && f.side === viewer.side,
    }
  }

  let bestSight: Sight | undefined
  for (const from of footprint(viewer.position, viewer.size))
    for (const to of footprint(target.position, target.size)) {
      let hindering = !soi && terrain(to) === 'hindering'
      let ally = false
      let clear = true
      const up = levelOf(board, from)
      const down = levelOf(board, to)
      for (const choices of lineCells(from, to)) {
        // The players pick the square that suits them best.
        const options = choices.map((c) => effect(c, up, down)).filter((e) => !e.blocks)
        if (!options.length) {
          clear = false
          break
        }
        const chosen = options.sort(
          (p, q) => Number(p.hindering) + Number(p.ally) - Number(q.hindering) - Number(q.ally),
        )[0]!
        hindering ||= chosen.hindering
        ally ||= chosen.ally
      }
      if (!clear) continue
      const penalty = 0 - Number(hindering) - Number(ally)
      const higher = !soi && up > down
      const score = (s: Sight) => s.penalty + Number(!!s.higher)
      const found: Sight = {
        clear: true,
        penalty,
        ...(higher && { higher }),
        ...(hindering && { hindering }),
        ...(ally && { ally }),
      }
      if (!bestSight || score(found) > score(bestSight)) bestSight = found
    }
  return bestSight ?? { clear: false, penalty: 0 }
}

/** An opponent a Ranged Attack may target from where the attacker stands, and the penalty to its roll. */
export interface RangedTarget {
  id: string
  range: number
  penalty: number
}

/**
 * The opponents within `reach` squares of the attacker, base to base, that it has Line of Sight to (rulebook p. 43).
 * A suggestion: the GM checks it on the table.
 */
export function rangedTargets(
  board: Board,
  attackerId: string,
  reach: number,
  isOpponent: (f: BoardFigure) => boolean,
): RangedTarget[] {
  const attacker = board.figures.find((f) => f.id === attackerId)
  if (!attacker) return []
  return board.figures
    .filter((f) => f.id !== attackerId && isOpponent(f))
    .flatMap((f) => {
      const distance = between(attacker, f)
      if (distance > reach) return []
      const seen = sight(board, attacker, f)
      return seen.clear ? [{ id: f.id, range: distance, penalty: seen.penalty }] : []
    })
    .sort((a, b) => a.range - b.range)
}
