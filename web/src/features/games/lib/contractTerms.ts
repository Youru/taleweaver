import type { ScenarioNode } from '@/features/scenarios'
import type { LogEntry } from '../api/types'

/**
 * The terms of a company's contract (crawl-spec C2, C6), as the API reads them (Engine/ContractTerms.cs): keep both
 * the same.
 */

/** The rounds played in the contract: the highest round each encounter reached, every encounter added. */
export function roundsPlayed(log: LogEntry[]): number {
  let total = 0
  let current = 0
  for (const line of log) {
    if (line.code === 'encounter') {
      total += current
      current = 0
    } else if (line.code === 'roundStart') {
      const round = Number(line.args?.round)
      if (Number.isFinite(round)) current = Math.max(current, round)
    }
  }
  return total + current
}

const squaresPerSide = 6

/**
 * An encounter at night: every tile without a fog area gets one of its own, hidden at the start but for the tiles of
 * a starting zone (ContractAffixes.AtNight).
 */
export function atNight(
  node: ScenarioNode | undefined,
  sizeOf: (ref: string) => { w?: number; h?: number } | undefined,
): ScenarioNode | undefined {
  const map = node?.map
  if (!node || !map) return node
  const starts = map.zones.filter((z) => z.kind?.toLowerCase().startsWith('start')).map((z) => z.rect)
  const areas = [...(map.areas ?? [])]
  let index = 0
  const tiles = map.tiles.map((tile) => {
    if (tile.area) return tile
    index++
    const id = `night-${index}`
    const size = sizeOf(tile.ref)
    const w = size?.w ?? squaresPerSide
    const h = size?.h ?? squaresPerSide
    const lit = starts.some((r) => r.x < tile.x + w && tile.x < r.x + r.w && r.y < tile.y + h && tile.y < r.y + r.h)
    areas.push({ id, revealedAtStart: lit, name: { en: `In the dark ${index}`, fr: `Dans le noir ${index}` } })
    return { ...tile, area: id }
  })
  return { ...node, map: { ...map, tiles, areas } }
}
