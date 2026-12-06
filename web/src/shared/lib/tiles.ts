/**
 * Tile sides are 6×6 squares, unless the pack gives a size (the Sheets of an Adventure Pack). A laid
 * tile's `x`, `y` are the top-left corner of its turned footprint: a quarter turn swaps width and height.
 */
export const SQUARES_PER_SIDE = 6

export interface TileSide {
  w: number
  h: number
}

const sides = new Map<string, TileSide>()

/** Records the size of each tile side, from the board pieces (called once they are loaded). */
export function registerTileSides(tiles: Record<string, { w?: number; h?: number }>) {
  for (const [ref, t] of Object.entries(tiles))
    sides.set(ref, { w: t.w ?? SQUARES_PER_SIDE, h: t.h ?? SQUARES_PER_SIDE })
}

/** The size of a side, tile not rotated (6×6 when unknown). */
export const sideOf = (ref: string): TileSide => sides.get(ref) ?? { w: SQUARES_PER_SIDE, h: SQUARES_PER_SIDE }

const quarterTurn = (rotation: number | null | undefined) => (((Math.round((rotation ?? 0) / 90) % 4) + 4) % 4) % 2 === 1

/** The rectangle a laid tile covers on the board. */
export function footprint(
  tile: { x: number; y: number; rotation?: number | null },
  side: TileSide,
): { x: number; y: number; w: number; h: number } {
  return quarterTurn(tile.rotation)
    ? { x: tile.x, y: tile.y, w: side.h, h: side.w }
    : { x: tile.x, y: tile.y, w: side.w, h: side.h }
}

/** The rectangle a laid tile covers, its size taken from the registered sides. */
export const tileRect = (tile: { ref: string; x: number; y: number; rotation?: number | null }) =>
  footprint(tile, sideOf(tile.ref))

/**
 * How to draw a laid tile's picture (SVG, `scale` pixels a square): the side, not rotated, centred on
 * the footprint, then turned about that centre.
 */
export function laidImage(
  tile: { x: number; y: number; rotation?: number | null },
  side: TileSide,
  scale: number,
): { x: number; y: number; width: number; height: number; transform: string } {
  const f = footprint(tile, side)
  const cx = (f.x + f.w / 2) * scale
  const cy = (f.y + f.h / 2) * scale
  return {
    x: cx - (side.w * scale) / 2,
    y: cy - (side.h * scale) / 2,
    width: side.w * scale,
    height: side.h * scale,
    transform: `rotate(${tile.rotation ?? 0} ${cx} ${cy})`,
  }
}
