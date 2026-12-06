import type { Cell, LogEntry } from '@/features/games'
import type { Advice } from './instructions'
import { isOpen, type Strike } from './strikes'

/**
 * Done: as often as asked, or against every target the board still offers when it is one against each.
 */
export function settled(strike: Strike, advice: Map<LogEntry, Advice[]> | undefined): boolean {
  if (!isOpen(strike)) return true
  if (!strike.each || !strike.done.length) return false
  const attacks = advice?.get(strike.entry)?.filter((a) => a.kind === 'attack') ?? []
  return attacks.every((a) => a.candidates.every((c) => !isOpen(strike, c.id)))
}

/**
 * The figures of this turn, other than `acting`, that still have something the app can follow to play:
 * an Attack or Spell not resolved, a suggested move not applied on the table. A group's figures play one
 * after the other: the next one's AI waits for them.
 */
export function unfinishedFigures(
  advice: Map<LogEntry, Advice[]> | undefined,
  strikes: Strike[],
  positionOf: (id: string) => Cell | undefined,
  acting: string | undefined,
): string[] {
  const result: string[] = []
  const add = (id: string) => {
    if (id !== acting && !result.includes(id)) result.push(id)
  }
  for (const strike of strikes) if (!settled(strike, advice)) add(strike.figure)
  for (const [entry, list] of advice ?? []) {
    const figure = entry.args?.instance
    if (!figure) continue
    for (const a of list) {
      if (a.kind !== 'move') continue
      const at = positionOf(a.mover?.id ?? figure)
      if (at && (at.x !== a.to.x || at.y !== a.to.y)) add(figure)
    }
  }
  return result
}
