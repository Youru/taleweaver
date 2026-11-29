/**
 * The lines the books draw over a board, shared by the table and the print: the currents (an arrowed line
 * along each lane) and the Elevation ledges (a dotted line between two squares of different levels).
 * Everything in squares, x to the east and y to the south.
 */

type Rect = { x: number; y: number; w: number; h: number }

export interface CurrentInput {
  rect?: Rect
  tile?: string
  direction?: string
  strength?: number
  /** Its arrows are printed on the tiles or the water tokens: nothing to draw over them. */
  printed?: boolean
  /** The colour the book draws it in ("blue", "green"); none: green when rapid, else blue. */
  color?: string
}

export interface CurrentLane {
  key: string
  /** Centre of the line. */
  x: number
  y: number
  /** Degrees clockwise from east. */
  angle: number
  /** In squares. */
  length: number
  /** Drawn green, as the books draw Rapid Currents: its colour, else when it moves figures more than 1 space. */
  rapid: boolean
  strength: number
}

const FLOW: Record<string, number> = { east: 0, south: 90, west: 180, north: 270 }
const STEP: Record<string, [number, number]> = { east: [1, 0], south: [0, 1], west: [-1, 0], north: [0, -1] }

/**
 * One line per lane of each current's area (one square wide), the way it flows. A lane that runs into another
 * current's square reaches half a square into it, so that the river reads as one stream where it turns.
 * `tileArea` gives the area of a current that names a tile instead of a rect.
 */
export function currentLanes(currents: CurrentInput[], tileArea: (ref: string) => Rect | undefined): CurrentLane[] {
  const areas = currents.flatMap((c) => {
    if (c.printed) return []
    const area = c.rect ?? (c.tile ? tileArea(c.tile) : undefined)
    return area && FLOW[c.direction ?? ''] !== undefined
      ? [{ area, direction: c.direction!, strength: c.strength ?? 1, color: c.color }]
      : []
  })
  const inCurrent = (x: number, y: number, self: number) =>
    areas.some(
      (a, i) => i !== self && x >= a.area.x && x < a.area.x + a.area.w && y >= a.area.y && y < a.area.y + a.area.h,
    )
  return areas.flatMap(({ area, direction, strength, color }, i) => {
    const angle = FLOW[direction]!
    const across = angle % 180 === 0
    const [dx, dy] = STEP[direction]!
    const lanes = across ? area.h : area.w
    return Array.from({ length: lanes }, (_, lane) => {
      const length = across ? area.w : area.h
      // The square just downstream of the lane's end
      const endX = across ? (dx > 0 ? area.x + area.w : area.x - 1) : area.x + lane
      const endY = across ? area.y + lane : dy > 0 ? area.y + area.h : area.y - 1
      const reach = inCurrent(endX, endY, i) ? 0.5 : 0
      const x = across ? area.x + area.w / 2 + (dx * reach) / 2 : area.x + lane + 0.5
      const y = across ? area.y + lane + 0.5 : area.y + area.h / 2 + (dy * reach) / 2
      return { key: `${i}-${lane}`, x, y, angle, length: length + reach, rapid: color ? color === 'green' : strength > 1, strength }
    })
  })
}

/** A current lane's path at `scale` units a square: centred, pointing +x, an arrow head downstream. */
export function lanePath(length: number, scale: number): string {
  const half = (length * scale) / 2 - scale * 0.12
  const head = scale * 0.26
  const wing = scale * 0.2
  return `M ${-half} 0 L ${half} 0 M ${half - head} ${-wing} L ${half} 0 L ${half - head} ${wing}`
}

export interface Ledge {
  key: string
  x1: number
  y1: number
  x2: number
  y2: number
}

/**
 * The Elevation ledges: a line between two squares of the board whose levels are both known (printed on the
 * tile or set by the scenario) and differ, as the books do: a tile with no Elevation printed next to a raised
 * one gets no line. `levels` maps "x,y" to the level; `board` lists the "x,y" of the squares on the tiles.
 */
export function elevationLedges(levels: Map<string, number>, board: Set<string>): Ledge[] {
  const differ = (a: string, b: string) =>
    board.has(b) && levels.has(a) && levels.has(b) && levels.get(a) !== levels.get(b)
  const ledges: Ledge[] = []
  for (const k of board) {
    const [x, y] = k.split(',').map(Number) as [number, number]
    if (differ(k, `${x + 1},${y}`)) ledges.push({ key: `v${k}`, x1: x + 1, y1: y, x2: x + 1, y2: y + 1 })
    if (differ(k, `${x},${y + 1}`)) ledges.push({ key: `h${k}`, x1: x, y1: y + 1, x2: x + 1, y2: y + 1 })
  }
  return ledges
}

/** The squares of a set of tiles, as "x,y". */
export function squaresOf(tiles: Rect[]): Set<string> {
  const squares = new Set<string>()
  for (const t of tiles)
    for (let x = t.x; x < t.x + t.w; x++) for (let y = t.y; y < t.y + t.h; y++) squares.add(`${x},${y}`)
  return squares
}

/** Sets the level of every square of the scenario's Elevation areas (over what the tiles print). */
export function raise(levels: Map<string, number>, areas: { level: number; rect?: Rect }[]) {
  for (const e of areas) {
    if (!e.rect) continue
    for (let x = e.rect.x; x < e.rect.x + e.rect.w; x++)
      for (let y = e.rect.y; y < e.rect.y + e.rect.h; y++) levels.set(`${x},${y}`, e.level)
  }
}

/** Starting squares the GM fills later (Wild Combat: the party arrives in round 2), not at the setup. */
export const LATE_START = 'lateStart'

/** Whether a figure of `n` squares at (x, y) stands on one of the round tokens. */
export function standsOnToken(f: { x: number; y: number; n: number }, tokens: Rect[]): boolean {
  return tokens.some((r) => f.x < r.x + r.w && r.x < f.x + f.n && f.y < r.y + r.h && r.y < f.y + f.n)
}
