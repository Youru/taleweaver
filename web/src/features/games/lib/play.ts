import { figureLabel } from '@/shared/lib/figureNames'
import type { EncounterCommand, EncounterState, LogEntry } from '../api/types'

/** The actions and abilities every adventurer has, with their SP (rulebook p. 38). */
export const actionCosts = [
  ['move', 1],
  ['extraMove', 1],
  ['attack', 2],
  ['encounterAction', 1],
  ['reequip', 1],
  ['dodge', 1],
  ['empower', 1],
] as const

/** How many times each action was paid since the turn began, those given back left out (as the engine counts them). */
export function paidThisTurn(log: readonly LogEntry[], figure: string): Map<string, number> {
  const paid = new Map<string, number>()
  const start = log.map((l) => l.code).lastIndexOf('turn')
  for (const line of log.slice(start + 1)) {
    const action = line.args?.action
    if (!action || line.args?.instance !== figure) continue
    if (line.code === 'spent') paid.set(action, (paid.get(action) ?? 0) + 1)
    else if (line.code === 'refunded' && paid.get(action)) paid.set(action, paid.get(action)! - 1)
  }
  return paid
}

export const reactionKinds = ['counter', 'counterDodged', 'break', 'redirect'] as const

/** "adventurer:Rook#2", a second Initiative Card, is still Rook's. */
export const adventurerOf = (id: string | undefined) =>
  id?.startsWith('adventurer:') ? id.slice('adventurer:'.length).split('#')[0] : undefined

/** "adventurer:Rook" → "Rook", "ally:wisp" → "wisp", a combatant by its name. */
export const figureName = (id: string | undefined | null) =>
  !id ? '' : (adventurerOf(id) ?? figureLabel(id.startsWith('ally:') ? id.slice('ally:'.length) : id))

/** Every figure in play, by id. */
export function figuresInPlay(encounter: EncounterState | undefined): string[] {
  if (!encounter) return []
  return [
    ...encounter.adventurers.filter((a) => !a.defeated).map((a) => `adventurer:${a.name}`),
    ...(encounter.allies ?? []).filter((a) => !a.defeated).map((a) => `ally:${a.id}`),
    ...encounter.combatants.filter((c) => !c.defeated).map((c) => c.instance),
  ]
}

/** Who plays now on the party's side: they spend the SP, and are proposed as who did it. */
export function playingNow(encounter: EncounterState | undefined): string[] {
  if (!encounter || !encounter.round || encounter.currentTurn < 0 || encounter.activation) return []
  const card = encounter.initiativeTrack[encounter.currentTurn]
  const name = adventurerOf(card)
  if (name) return [`adventurer:${name}`]
  return (encounter.allies ?? []).filter((a) => !a.defeated && a.trackCard === card).map((a) => `ally:${a.id}`)
}

/**
 * Who did what is reported, as the app reads it: the adventurer or ally reacting while the turn waits, else the one
 * whose turn it is. null: nobody known, the engine asks if the scenario needs it.
 */
export function proposedAuthor(encounter: EncounterState | undefined): string | null {
  const reactor = encounter?.reactions?.at(-1)?.figure
  if (reactor && (reactor.startsWith('adventurer:') || reactor.startsWith('ally:'))) return reactor
  return playingNow(encounter)[0] ?? null
}

/**
 * Who did it, put on what asks for it (an opponent hurt or Defeated, a token, an End Condition) unless already said.
 * null: nobody known, the engine asks if the scenario needs it.
 */
export function withAuthor(command: EncounterCommand, author: string | null): EncounterCommand {
  switch (command.type) {
    case 'damage':
      if (command.amount <= 0 || command.instance.startsWith('adventurer:') || command.instance.startsWith('ally:'))
        return command
      break
    case 'defeat':
      if (command.instance.startsWith('adventurer:') || command.instance.startsWith('ally:')) return command
      break
    case 'activateToken':
    case 'endCondition':
    case 'readHiddenRule':
      break
    default:
      return command
  }
  return command.author !== undefined || !author ? command : { ...command, author }
}

/**
 * Health as everyone reads it, the players' phones included: what is left, a bar full when unhurt.
 * Without a known Health, only the Damage taken ("−3").
 */
export function healthLeft(damage: number, health: number | null | undefined) {
  if (!health) return { text: `−${damage}`, share: 0, tone: 'ok' as const }
  const left = Math.max(0, health - damage)
  const share = (left / health) * 100
  return { text: `${left} / ${health}`, share, tone: share <= 25 ? 'critical' : share <= 50 ? 'low' : ('ok' as const) }
}
