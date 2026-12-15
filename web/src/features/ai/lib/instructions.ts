import type { Cell } from '@/features/games'
import { alliesOf, byDistance, EFFECTS, opponentsOf, SOI } from './conditions'
import { between, footprint, inReach, key, reachable, sight, type Board, type BoardFigure, type Reach } from './grid'

/** Who an Attack or a Spell goes to, as the AI step words it. */
export type TargetRule =
  | { kind: 'nearest' | 'farthest' | 'same' | 'each' | 'any' }
  /** A criterion the board does not show ("the opponent with the most Damage"): the GM decides. */
  | { kind: 'criterion'; text: string }
  /**
   * Opponents with (or without) an Effect first, as the GM reported them ("prioritizing an opponent
   * with Darkness"); `rest`: what else the card says, left to the GM.
   */
  | { kind: 'effect'; effect: string; has: boolean; rest?: string }
  /** "the opponent with the most Effects". */
  | { kind: 'mostEffects' }
  /** "The opponent within Range 4 of the most Adlet Type Combatants": counted from them, not from the figure. */
  | { kind: 'mostTagged'; tag: string; n: number }
  /** Opponents in or adjacent to a token of this kind within SOI ("…a space that had a Miasma token"). */
  | { kind: 'nearToken'; token: string }
  /** "the ally with the most Damage". */
  | { kind: 'mostDamage' }
  /** "Remove a Negative Effect from an ally": one with a Negative Effect. */
  | { kind: 'negativeEffect' }

/** How a MOVE is worded on the card (rulebook p. 62). */
export type MoveRule =
  /** `nearOpponent`: the ally nearest to an opponent. */
  | {
      kind: 'towards'
      who: 'opponent' | 'ally'
      pick: 'nearest' | 'farthest' | 'nearOpponent'
      tag?: string
      name?: string
    }
  /**
   * "MOVE to put as many allies as possible within SOI", "MOVE to be within Range 2 of as many Sickle allies":
   * the most figures of the kind within Range `n` (SOI: in Line of Sight too), `spaces` at most.
   */
  | {
      kind: 'putMost'
      who: 'opponent' | 'ally' | 'figure'
      n: number
      damaged?: boolean
      tag?: string
      spaces?: number
      except?: string
    }
  /** "MOVE 2 spaces towards the opponent within the SOI of the most Adlet Type Combatants". */
  | { kind: 'towardsMostTagged'; tag: string; spaces?: number }
  /** "SWAP places with the farthest ally within 6 spaces": no path needed. */
  | { kind: 'swap'; who: 'opponent' | 'ally'; max: number }
  /** "MOVE 4 spaces towards the most opponents": as close as it can to all of them, `n` spaces at most. */
  | { kind: 'mostOpponents'; n?: number }
  /** "WARP to an unoccupied space within SOI to put as many opponents as possible within SOI": no path needed. */
  | { kind: 'warpMost' }
  /** "at up to Range N" (go as far as N), or "within Range N" (move only if farther). */
  | { kind: 'range'; n: number; upTo: boolean; pick: 'nearest' | 'farthest' | 'criterion'; withinMovement: boolean }
  | { kind: 'adjacentMany' }
  | { kind: 'flee'; n?: number }
  /** "MOVE towards the nearest Totem", "MOVE towards the Red Objective token", "adjacent to the farthest Totem". */
  | { kind: 'towardsToken'; token: string; color?: string; farthest?: boolean }
  /** "WARP to be adjacent to the nearest Itlum Deposit token within movement range": no path needed. */
  | { kind: 'warpToToken'; token: string }
  | { kind: 'away'; n: number }
  /** "MOVE to Flank the nearest flankable opponent": opposite an ally adjacent to it (rulebook p. 50). */
  | { kind: 'flank'; previous?: boolean }
  /**
   * Another figure WARPs to a free space within Range `n` of the acting one: as close to the opponents as it can
   * ("as close to as many opponents as possible"), or the space nearest to where it stands.
   */
  | { kind: 'warpBeside'; n: number; closeTo: 'opponents' | 'self' }
  /** LEAP n in a straight line, to land on as many opponents as possible (they are DISPLACED). */
  | { kind: 'leap'; n: number }

export type Action =
  /** `melee`: a Reach (or Adjacent), shortened by Elevation changes (rulebook p. 22). */
  /**
   * `allies`: an ability on the acting figure's side ("Another ally within SOI Gains Barrier"), the acting
   * figure too unless `other`.
   */
  | {
      kind: 'attack'
      spell: boolean
      range: number
      melee?: boolean
      times?: number
      target: TargetRule
      allies?: boolean
      other?: boolean
      /** Allies of this Tag only ("All other Sickle Type allies"). */
      tag?: string
      /** No roll against it: the ability simply affects whom it names (a HEAL, "All adjacent opponents are PUSHED"). */
      affect?: boolean
    }
  | {
      kind: 'move'
      rule: MoveRule
      /** Another figure moves ("All other allies move 4 spaces…", "The nearest Adlet Drudge moves…"), `spaces` at most. */
      mover?: { pick: 'allOthers' } | { pick: 'nearest'; name: string }
      spaces?: number
    }

/** The sentences of an instruction ("Make a [Melee] ATK. THEN: MOVE …"), questions left out. */
function sentences(text: string): string[] {
  return text
    .split(/\bTHEN:?|•|(?<=\.)\s+/)
    .map((s) => s.trim())
    .filter((s) => s && !s.endsWith('?'))
}

function targetRule(rest: string): TargetRule {
  if (/\b(each|all)\b|different/.test(rest)) return { kind: 'each' }
  if (/same (target|opponent)/.test(rest)) return { kind: 'same' }
  if (/farthest/.test(rest)) return { kind: 'farthest' }
  if (/nearest/.test(rest)) return { kind: 'nearest' }
  const criterion = /(?:against|prioritizing) (?:the |an )?(?:adjacent )?opponent (with .+|without .+)/.exec(rest)
  if (criterion?.[1]) {
    const text = criterion[1].replace(/\.$/, '')
    if (/^with the most effects\b/.test(text)) return { kind: 'mostEffects' }
    const effect = /^(with|without) (\w+)\b(.*)$/.exec(text)
    if (effect && EFFECTS.includes(effect[2]!)) {
      const rest = effect[3]!.replace(/^[\s,]+/, '').trim()
      return { kind: 'effect', effect: effect[2]!, has: effect[1] === 'with', ...(rest ? { rest: text } : {}) }
    }
    return { kind: 'criterion', text }
  }
  return { kind: 'any' }
}

/** "adlet type", "sickle type combatants", "sickle allies" → TYPE:ADLET, TYPE:SICKLE. */
const typeTag = (s: string) => {
  const m = /\b(\w+) (?:type\b|allies\b)/.exec(s)
  return m && !/^(as|many|other|damaged|the|of)$/.test(m[1]!) ? `TYPE:${m[1]!.toUpperCase()}` : undefined
}

/** A name without its article: "the Abyssal Adlet" → abyssal adlet. */
const bare = (name: string) => name.toLowerCase().replace(/^the /, '')

function parseMove(text: string): MoveRule | undefined {
  // "Burrow and MOVE towards the nearest ally": the move
  const s = text.replace(/^(?:un-)?burrow and /, '')
  const warpToken = /^warp to be adjacent to the nearest ([a-z ]+?) tokens? within movement range/.exec(s)
  if (warpToken) return { kind: 'warpToToken', token: warpToken[1]!.replace(/ /g, '-') }
  const swap = /^swap places with the farthest (opponent|ally) within (?:(\d+) spaces|line of sight)/.exec(s)
  if (swap) return { kind: 'swap', who: swap[1] as 'opponent' | 'ally', max: swap[2] ? Number(swap[2]) : 999 }
  if (/^warp to an unoccupied space within soi to put as many opponents as possible within soi/.test(s))
    return { kind: 'warpMost' }
  // The figure itself moves ("MOVE …", "If the Attack hit, move …"); not "FU: Move the target …".
  if (/^move to flank the nearest flankable opponent/.test(s)) return { kind: 'flank' }
  if (/^move to flank the target of the previous/.test(s)) return { kind: 'flank', previous: true }
  const leap = /^leap (\d+) to be on the most opponents/.exec(s)
  if (leap) return { kind: 'leap', n: Number(leap[1]) }
  if (!/^(if [^,]*, )?move\b/.test(s) || /move action/.test(s) || /^if no /.test(s)) return undefined
  const away = /(\d+) spaces (?:farther|away) from the target/.exec(s)
  if (away) return { kind: 'away', n: Number(away[1]) }
  if (/adjacent to as many opponents/.test(s)) return { kind: 'adjacentMany' }
  if (/towards the ally nearest to an opponent/.test(s)) return { kind: 'towards', who: 'ally', pick: 'nearOpponent' }
  const typedNear = /towards an? (\w+) type ally that is nearest to an opponent/.exec(s)
  if (typedNear)
    return { kind: 'towards', who: 'ally', pick: 'nearOpponent', tag: `TYPE:${typedNear[1]!.toUpperCase()}` }
  const mostTagged = /^move (?:(\d+) spaces? )?towards the opponent within the soi of the most (\w+) type/.exec(s)
  if (mostTagged)
    return {
      kind: 'towardsMostTagged',
      tag: `TYPE:${mostTagged[2]!.toUpperCase()}`,
      ...(mostTagged[1] && { spaces: Number(mostTagged[1]) }),
    }
  // "MOVE (4 spaces) to put as many … within SOI", "MOVE to be within Range 2 of as many … as possible"
  const put =
    /^move (?:(\d+) spaces? )?to (?:put as many ([a-z ]+?)(?: as possible)? within soi|be within range (\d+) of as many ([a-z ]+?) as possible)/.exec(
      s,
    )
  if (put) {
    // "allies other than Cave Sickle Defenders": not those
    const other = /other than ([a-z ]+?)s? as possible/.exec(s)?.[1]
    const what = put[2] ?? put[4]!
    const who = /opponent/.test(what) ? 'opponent' : /figure/.test(what) ? 'figure' : 'ally'
    const tag = typeTag(what)
    return {
      kind: 'putMost',
      who,
      n: put[3] ? Number(put[3]) : SOI,
      ...(/damaged/.test(what) && { damaged: true }),
      ...(tag && { tag }),
      ...(put[1] && { spaces: Number(put[1]) }),
      ...(other && { except: other }),
    }
  }
  const most = /^move (?:(\d+) spaces? )?towards the most opponents/.exec(s)
  if (most) return most[1] ? { kind: 'mostOpponents', n: Number(most[1]) } : { kind: 'mostOpponents' }
  if (/(farthest|furthest) space (possible )?from (any )?opponents?/.test(s)) return { kind: 'flee' }
  const farther = /^move up to (\d+) spaces farther from opponents/.exec(s)
  if (farther) return { kind: 'flee', n: Number(farther[1]) }
  const totem = /^move (?:to be adjacent to|towards) the (nearest|farthest) totem/.exec(s)
  if (totem) return { kind: 'towardsToken', token: 'totem', ...(totem[1] === 'farthest' && { farthest: true }) }
  const colored = /^move towards the (\w+) (objective|exit)(?: token)?/.exec(s)
  if (colored) return { kind: 'towardsToken', token: colored[2]!, color: colored[1]! }
  const manyOpponents = /^move to be at up to (?:reach|range) (\d+) from (?:as many|up to \d+) opponents/.exec(s)
  if (manyOpponents) return { kind: 'putMost', who: 'opponent', n: Number(manyOpponents[1]) }
  // A criterion the board does not show: towards the opponent the GM picks
  if (/^move towards the opponent with the best casting die/.test(s))
    return { kind: 'range', n: 1, upTo: false, pick: 'criterion', withinMovement: /within movement range/.test(s) }
  // "MOVE to put the nearest opponent within SOI": within Range 4 of it
  if (/to put the nearest opponent within soi/.test(s))
    return { kind: 'range', n: 4, upTo: false, pick: 'nearest', withinMovement: /within movement range/.test(s) }
  const towards = /towards? the (nearest|farthest) (opponent|ally)\b(?!\s+adjacent)/.exec(s)
  if (towards)
    return { kind: 'towards', pick: towards[1] as 'nearest' | 'farthest', who: towards[2] as 'opponent' | 'ally' }
  const withinMovement = /within movement range/.test(s)
  const pick = (who: string | undefined) =>
    /farthest/.test(who ?? '') ? 'farthest' : /with |without /.test(who ?? '') ? 'criterion' : 'nearest'
  const ranged =
    /to be (at up to|up to|within) (?:range|reach) (\d+) from (the [a-z ]+opponent|an adjacent opponent|adjacent opponents)/.exec(
      s,
    )
  if (ranged)
    return { kind: 'range', n: Number(ranged[2]), upTo: ranged[1] !== 'within', pick: pick(ranged[3]), withinMovement }
  // "MOVE to be up to 3 spaces away from the nearest opponent": keeps its distance, as "at up to Range 3"
  const spaced = /to be up to (\d+) spaces away from (the [a-z ]+opponent)/.exec(s)
  if (spaced) return { kind: 'range', n: Number(spaced[1]), upTo: true, pick: pick(spaced[2]), withinMovement }
  const within = /to be within (?:range|reach) (\d+) of the (nearest|farthest) opponent/.exec(s)
  if (within) return { kind: 'range', n: Number(within[1]), upTo: false, pick: pick(within[2]), withinMovement }
  const adjacent = /adjacent to (the [a-z ]*opponent(?: with [a-z ]+)?|an opponent)/.exec(s)
  if (adjacent) return { kind: 'range', n: 1, upTo: false, pick: pick(adjacent[1]), withinMovement }
  // "MOVE towards Aisling": a figure named on the card
  const named = /^move towards (?!the |an? )([a-z][a-z' -]+?)\.?$/.exec(s)
  if (named) return { kind: 'towards', who: 'ally', pick: 'nearest', name: named[1]! }
  return undefined
}

/** The Attacks, Spells and moves the helper can work out in one AI instruction. */
export function parseInstruction(text: string): Action[] {
  const actions: Action[] = []
  for (const sentence of sentences(text)) {
    const s = sentence.toLowerCase().replace(/\s+/g, ' ')
    const attack = /\[(melee|ranged)\]\s*(\d+)?\s*atks?\b(.*)/.exec(s)
    if (attack) {
      const reach = /reach (\d+)/.exec(s)
      const range = attack[1] === 'ranged' ? Number(attack[2] ?? 1) : reach ? Number(reach[1]) : 1
      const melee = attack[1] === 'melee'
      // "Make 2 [Melee] ATKS"
      const times = Number(/\b([2-9]) \[(?:melee|ranged)\][\s\d]*atks\b/.exec(s)?.[1] ?? 1)
      actions.push({
        kind: 'attack',
        spell: false,
        range,
        ...(melee && { melee }),
        ...(times > 1 && { times }),
        target: targetRule(attack[3] ?? ''),
      })
      continue
    }
    // THROW: (die) within Range 4 and Line of Sight (rulebook); LATCH onto an adjacent opponent
    const thrown = /^throw ?: ?purple\b(.*)/.exec(s) ?? /^latch onto (.*)/.exec(s)
    if (thrown) {
      const latch = s.startsWith('latch')
      actions.push({
        kind: 'attack',
        spell: false,
        range: latch ? 1 : 4,
        ...(latch && { melee: true }),
        target: targetRule(latch ? `against ${thrown[1]}` : thrown[1]!),
      })
      continue
    }
    const spell = /\bspell \d+(.*)/.exec(s)
    if (spell) {
      const rest = spell[1] ?? ''
      const adjacent = /adjacent/.test(rest)
      const range = adjacent ? 1 : /line of sight/.test(rest) ? 999 : SOI
      actions.push({ kind: 'attack', spell: true, range, ...(adjacent && { melee: true }), target: targetRule(rest) })
      continue
    }
    // Abilities on the figure's own side: whom they go to
    const help =
      /^(another |an |the )?ally (?:within soi (?:with the most damage heals|gains \w+)|with the most damage in soi heals)|^remove a negative effect from an ally (?:in|within) soi/.exec(
        s,
      )
    if (help) {
      const target: TargetRule = /most damage/.test(s)
        ? { kind: 'mostDamage' }
        : /negative effect/.test(s)
          ? { kind: 'negativeEffect' }
          : { kind: 'any' }
      actions.push({
        kind: 'attack',
        spell: true,
        range: SOI,
        target,
        allies: true,
        affect: true,
        ...(help[1] === 'another ' && { other: true }),
      })
      continue
    }
    const typedAllies =
      /^all (other )?(?:(\w+) type (?:allies|combatants)|allies) (?:in|within) soi\b|^all adjacent allies\b/.exec(s)
    if (typedAllies) {
      const adjacent = /^all adjacent/.test(s)
      actions.push({
        kind: 'attack',
        spell: true,
        range: adjacent ? 1 : SOI,
        ...(adjacent && { melee: true }),
        target: { kind: 'each' },
        allies: true,
        other: true,
        affect: true,
        ...(typedAllies[2] && { tag: `TYPE:${typedAllies[2].toUpperCase()}` }),
      })
      continue
    }
    if (/^all opponents within soi are\b/.test(s)) {
      actions.push({ kind: 'attack', spell: true, range: SOI, target: { kind: 'each' }, affect: true })
      continue
    }
    const mostTagged = /^the opponent within range (\d+) of the most (\w+) type/.exec(s)
    if (mostTagged) {
      const tag = `TYPE:${mostTagged[2]!.toUpperCase()}`
      actions.push({
        kind: 'attack',
        spell: true,
        range: 999,
        target: { kind: 'mostTagged', tag, n: Number(mostTagged[1]) },
        affect: true,
      })
      continue
    }
    const nearToken = /^opponents in or adjacent to a space that had an? (\w+) token/.exec(s)
    if (nearToken) {
      actions.push({
        kind: 'attack',
        spell: true,
        range: SOI,
        target: { kind: 'nearToken', token: nearToken[1]! },
        affect: true,
      })
      continue
    }
    if (
      /^(all adjacent opponents are|each adjacent opponent is)\b|^push \d+, force \d+ all adjacent opponents/.test(s)
    ) {
      actions.push({ kind: 'attack', spell: true, range: 1, melee: true, target: { kind: 'each' }, affect: true })
      continue
    }
    const others = /^all other allies move (\d+) spaces towards (.+?)\.?$/.exec(s)
    if (others) {
      actions.push({
        kind: 'move',
        rule: { kind: 'towards', who: 'ally', pick: 'nearest', name: others[2]! },
        mover: { pick: 'allOthers' },
        spaces: Number(others[1]),
      })
      continue
    }
    // "WARP the Whimsie to an unoccupied space within SOI of the Lure Bear, as close to…", "WARP Aisling adjacent to Nightingale"
    const warped =
      /^warp (?:the )?([a-z]+) to an unoccupied space within soi of [a-z ]+, as close to as many opponents/.exec(s) ??
      /^warp (?:the )?([a-z]+) adjacent to [a-z ]+?\.?$/.exec(s)
    if (warped) {
      const adjacent = / adjacent to /.test(s)
      actions.push({
        kind: 'move',
        rule: { kind: 'warpBeside', n: adjacent ? 1 : SOI, closeTo: adjacent ? 'self' : 'opponents' },
        mover: { pick: 'nearest', name: warped[1]! },
      })
      continue
    }
    const nearestMoves = /^the nearest ([a-z ]+?) moves up to (\d+) spaces to be adjacent to as many opponents/.exec(s)
    if (nearestMoves) {
      actions.push({
        kind: 'move',
        rule: { kind: 'adjacentMany' },
        mover: { pick: 'nearest', name: nearestMoves[1]! },
        spaces: Number(nearestMoves[2]),
      })
      continue
    }
    const move = parseMove(s)
    if (move) actions.push({ kind: 'move', rule: move })
  }
  return actions
}

/** A figure that could be targeted, and how far it is. */
export interface Candidate {
  id: string
  name: string
  range: number
  /** Penalty to the Attack roll from Hindering Terrain or allies in the way (0 or less). */
  penalty?: number
  /** Higher than the target: +1 to the Attack roll (rulebook p. 22). */
  higher?: boolean
}

/** Whom an Attack or Spell (`attack`), or an ability with no roll (`affect`), goes to. */
export interface TargetAdvice {
  kind: 'attack' | 'affect'
  spell: boolean
  range: number
  /** Eligible targets, the suggested one first. */
  candidates: Candidate[]
  /** Every candidate is attacked (each, all, different opponents). */
  each: boolean
  /** The suggested target, when the board tells. */
  target?: Candidate
  criterion?: string
}

export type Advice =
  | (TargetAdvice & { kind: 'attack' })
  | (TargetAdvice & { kind: 'affect' })
  | {
      kind: 'move'
      from: Cell
      to: Cell
      cost: number
      toward?: string
      criterion?: boolean
      /** The figure that moves, when not the acting one. */
      mover?: { id: string; name: string }
    }
  | { kind: 'stay'; at: Cell }

export interface TurnContext {
  board: Board
  acting: BoardFigure
  /** The acting figure's Movement, when the card prints a number. */
  movement?: number
  /** Whom each Attack was resolved against, by instruction then Attack: "the same target" is that one. */
  struck?: (string | undefined)[][]
}

const candidate = ({ figure, range }: { figure: BoardFigure; range: number }): Candidate => ({
  id: figure.id,
  name: figure.name,
  range,
})

function attackAdvice(
  action: Extract<Action, { kind: 'attack' }>,
  board: Board,
  acting: BoardFigure,
  previous: Candidate | undefined,
): Extract<Advice, { kind: 'attack' }> {
  // Within range and in Line of Sight (a Spell's SOI only stops at Obstructing Terrain)
  const soi = action.spell && action.range === SOI
  const pool = action.allies
    ? [...(action.other ? [] : [acting]), ...alliesOf(board, acting)].filter(
        (f) => !action.tag || !!f.tags?.includes(action.tag),
      )
    : opponentsOf(board, acting)
  const seen = new Map(
    pool.map((o) => [o.id, o.id === acting.id ? { clear: true, penalty: 0 } : sight(board, acting, o, soi)] as const),
  )
  const eligible = byDistance(acting, pool).filter(
    (o) =>
      (action.melee ? inReach(board, acting, o.figure, action.range) : o.range <= action.range) &&
      seen.get(o.figure.id)?.clear,
  )
  const rule0 = action.target
  if (rule0.kind === 'mostTagged' || rule0.kind === 'nearToken') {
    // Counted from the tagged figures or the tokens, not from the acting figure
    const tagged = rule0.kind === 'mostTagged' ? board.figures.filter((f) => f.tags?.includes(rule0.tag)) : []
    const cells = (board.tokens ?? [])
      .filter((t) => rule0.kind === 'nearToken' && t.kind === rule0.token)
      .map((t) => t.at)
      .filter((at) => between(acting, { ...acting, position: at, size: 1 }) <= SOI)
    const score = (o: BoardFigure) =>
      rule0.kind === 'mostTagged'
        ? tagged.filter((t) => between(t, o) <= rule0.n).length
        : cells.some((at) => between(o, { ...o, position: at, size: 1 }) <= 1)
          ? 1
          : 0
    const ordered = byDistance(acting, pool)
      .filter((o) => score(o.figure) > 0)
      .sort((a, b) => score(b.figure) - score(a.figure) || a.figure.initiative - b.figure.initiative)
    const candidates = ordered.map(candidate)
    const each = rule0.kind === 'nearToken'
    return {
      kind: 'attack',
      spell: action.spell,
      range: action.range,
      candidates,
      each,
      target: each ? undefined : candidates[0],
    }
  }
  // Ties, and any target the card leaves open, go to the figure closer to the front of the Initiative Track.
  const byInitiative = [...eligible].sort((a, b) => a.figure.initiative - b.figure.initiative)
  const rule = action.target
  let ordered = byInitiative
  if (rule.kind === 'nearest') ordered = eligible
  if (rule.kind === 'farthest')
    ordered = [...eligible].sort((a, b) => b.range - a.range || a.figure.initiative - b.figure.initiative)
  if (rule.kind === 'effect') {
    const holds = (f: BoardFigure) => (f.effects ?? []).includes(rule.effect) === rule.has
    ordered = [...byInitiative.filter((o) => holds(o.figure)), ...byInitiative.filter((o) => !holds(o.figure))]
  }
  if (rule.kind === 'mostDamage')
    ordered = [...byInitiative].filter((o) => o.figure.damage > 0).sort((a, b) => b.figure.damage - a.figure.damage)
  if (rule.kind === 'negativeEffect')
    ordered = byInitiative.filter((o) => (o.figure.effects ?? []).some((e) => NEGATIVE.includes(e)))
  if (rule.kind === 'mostEffects')
    ordered = [...byInitiative].sort((a, b) => (b.figure.effects?.length ?? 0) - (a.figure.effects?.length ?? 0))
  if (rule.kind === 'same' && previous) {
    const same = eligible.find((o) => o.figure.id === previous.id)
    ordered = same ? [same, ...byInitiative.filter((o) => o !== same)] : byInitiative
  }
  const candidates = ordered.map((o) => {
    const view = seen.get(o.figure.id)
    return {
      ...candidate(o),
      penalty: view?.penalty || undefined,
      ...(!action.spell && view?.higher && { higher: true }),
    }
  })
  const criterion = rule.kind === 'criterion' ? rule.text : rule.kind === 'effect' ? rule.rest : undefined
  const decided = !criterion && rule.kind !== 'each'
  return {
    kind: 'attack',
    spell: action.spell,
    range: action.range,
    candidates,
    each: rule.kind === 'each',
    target: decided ? candidates[0] : undefined,
    criterion,
  }
}

/** The Effects that harm (rulebook p. 47): the others (Barrier, Courage, Haste…) help. */
const NEGATIVE = ['condemn', 'darkness', 'disease', 'paralyze', 'poison', 'wilt', 'sedate']

/** The best square for `score` (highest), the cheapest when several are as good. */
function best(squares: Reach[], score: (at: Cell) => number): Reach | undefined {
  let chosen: Reach | undefined
  let top = -Infinity
  for (const s of squares) {
    const value = score(s.at)
    if (value > top || (value === top && chosen && s.cost < chosen.cost)) {
      chosen = s
      top = value
    }
  }
  return chosen
}

function moveAdvice(
  rule: MoveRule,
  context: TurnContext,
  acting: BoardFigure,
  previous: Candidate | undefined,
): Advice | undefined {
  const { board } = context
  const at = (cell: Cell) => ({ ...acting, position: cell })
  const opponents = opponentsOf(board, acting)
  if (rule.kind === 'leap') {
    // Straight orthogonal line, over figures and Terrain but Obstructing; it may land on figures (DISPLACED)
    let found: { at: Cell; cost: number; hit: number } | undefined
    for (const [dx, dy] of [
      [1, 0],
      [-1, 0],
      [0, 1],
      [0, -1],
    ] as const)
      for (let n = 1; n <= rule.n; n++) {
        const cell = { x: acting.position.x + dx * n, y: acting.position.y + dy * n }
        const cells = footprint(cell, acting.size)
        if (cells.some((c) => !board.squares.has(key(c)) || board.terrain?.get(key(c)) === 'obstructing')) break
        const covered = new Set(cells.map(key))
        const hit = opponents.filter(
          (o) => o.size <= acting.size && footprint(o.position, o.size).some((c) => covered.has(key(c))),
        ).length
        if (hit && (!found || hit > found.hit || (hit === found.hit && n < found.cost)))
          found = { at: cell, cost: n, hit }
      }
    return found
      ? { kind: 'move', from: acting.position, to: found.at, cost: found.cost }
      : { kind: 'stay', at: acting.position }
  }
  if (rule.kind === 'warpMost') {
    // Any free square within SOI (rulebook: a WARP ignores the way there), most opponents within SOI from there
    const taken = new Set(board.figures.filter((f) => f.id !== acting.id).map((f) => key(f.position)))
    const options: Reach[] = [...board.squares]
      .map((k) => {
        const [x, y] = k.split(',').map(Number) as [number, number]
        return { at: { x, y }, cost: between(acting, at({ x, y })) }
      })
      .filter(
        (s) =>
          s.cost <= SOI &&
          !taken.has(key(s.at)) &&
          !['obstructing', 'dangerous'].includes(board.terrain?.get(key(s.at)) ?? '') &&
          sight(board, acting, at(s.at), true).clear,
      )
    const chosen = best(
      options,
      (c) => 100 * opponents.filter((o) => between(at(c), o) <= SOI && sight(board, at(c), o, true).clear).length,
    )
    if (!chosen || key(chosen.at) === key(acting.position)) return chosen ? { kind: 'stay', at: chosen.at } : undefined
    return { kind: 'move', from: acting.position, to: chosen.at, cost: chosen.cost }
  }
  if (rule.kind === 'warpToToken') {
    if (context.movement === undefined) return undefined
    const taken = new Set(board.figures.filter((f) => f.id !== acting.id).map((f) => key(f.position)))
    const cells = (board.tokens ?? []).filter((t) => t.kind === rule.token).map((t) => key(t.at))
    const options: Reach[] = [...board.squares]
      .map((k) => {
        const [x, y] = k.split(',').map(Number) as [number, number]
        return { at: { x, y }, cost: between(acting, at({ x, y })) }
      })
      .filter(
        (s) =>
          s.cost <= context.movement! &&
          !taken.has(key(s.at)) &&
          !cells.includes(key(s.at)) &&
          board.terrain?.get(key(s.at)) !== 'obstructing' &&
          cells.some((c) => {
            const [x, y] = c.split(',').map(Number) as [number, number]
            return Math.max(Math.abs(x - s.at.x), Math.abs(y - s.at.y)) === 1
          }),
      )
    const chosen = best(options, (c) => -between(acting, at(c)))
    if (!chosen) return undefined
    if (key(chosen.at) === key(acting.position)) return { kind: 'stay', at: chosen.at }
    return { kind: 'move', from: acting.position, to: chosen.at, cost: chosen.cost }
  }
  if (rule.kind === 'swap') {
    const pool = rule.who === 'opponent' ? opponents : alliesOf(board, acting)
    const far = byDistance(acting, pool)
      .filter((o) => o.range <= rule.max && (rule.max < 999 || sight(board, acting, o.figure).clear))
      .sort((a, b) => b.range - a.range || a.figure.initiative - b.figure.initiative)[0]
    if (!far) return undefined
    return { kind: 'move', from: acting.position, to: far.figure.position, cost: 0, toward: far.figure.name }
  }
  if (context.movement === undefined) return undefined
  const squares = reachable(board, acting, context.movement)
  let chosen: Reach | undefined
  let toward: BoardFigure | undefined
  let criterion = false

  if (rule.kind === 'flank') {
    // Opposite side or corner of a single-space opponent from an ally adjacent to it
    const allies = alliesOf(board, acting).filter((f) => f.id !== acting.id && f.size === 1)
    const pool = byDistance(acting, opponents).filter(
      (o) => o.figure.size === 1 && (!rule.previous || o.figure.id === previous?.id),
    )
    for (const { figure: target } of pool) {
      const spots = new Set(
        allies
          .filter((a) => between(a, target) === 1)
          .map((a) => key({ x: 2 * target.position.x - a.position.x, y: 2 * target.position.y - a.position.y })),
      )
      const options = squares.filter((sq) => spots.has(key(sq.at)))
      const chosen = best(options, () => 0)
      if (!chosen) continue
      if (key(chosen.at) === key(acting.position)) return { kind: 'stay', at: chosen.at }
      return { kind: 'move', from: acting.position, to: chosen.at, cost: chosen.cost, toward: target.name }
    }
    return undefined
  }
  switch (rule.kind) {
    case 'towards': {
      const pool =
        rule.who === 'opponent'
          ? opponents
          : board.figures.filter(
              (f) =>
                f.side === acting.side &&
                f.id !== acting.id &&
                (!rule.tag || !!f.tags?.includes(rule.tag)) &&
                (!rule.name || [f.card, f.name].some((n) => !!n && bare(n).startsWith(bare(rule.name!)))),
            )
      const nearOpponent = (f: BoardFigure) => Math.min(99, ...opponents.map((o) => between(f, o)))
      /**
       * "Nearest" is counted with the rules of the action (rulebook p. 62): for a MOVE, the spaces to walk to a
       * square adjacent to the figure, around walls, not the Range as the crow flies. Out of reach: after the others.
       */
      const paths = reachable(board, acting, 99)
      const walk = (f: BoardFigure) =>
        Math.min(99, ...paths.filter((s) => inReach(board, { ...acting, position: s.at }, f, 1)).map((s) => s.cost))
      const sorted =
        rule.pick === 'nearOpponent'
          ? byDistance(acting, pool).sort(
              (a, b) => nearOpponent(a.figure) - nearOpponent(b.figure) || a.range - b.range,
            )
          : byDistance(acting, pool)
              .map((o) => ({ ...o, walk: walk(o.figure) }))
              .sort((a, b) => a.walk - b.walk || a.range - b.range || a.figure.initiative - b.figure.initiative)
      toward = (
        rule.pick !== 'farthest'
          ? sorted[0]
          : [...sorted].sort((a, b) => b.range - a.range || a.figure.initiative - b.figure.initiative)[0]
      )?.figure
      if (toward) chosen = best(squares, (c) => -between(at(c), toward!))
      break
    }
    case 'range': {
      let sorted = byDistance(acting, opponents)
      if (rule.withinMovement) {
        const inReach = sorted.filter((o) => squares.some((s) => between(at(s.at), o.figure) <= rule.n))
        if (inReach.length) sorted = inReach
      }
      if (rule.pick === 'farthest')
        sorted = [...sorted].sort((a, b) => b.range - a.range || a.figure.initiative - b.figure.initiative)
      if (rule.pick === 'criterion') {
        criterion = true
        sorted = [...sorted].sort((a, b) => a.figure.initiative - b.figure.initiative)
      }
      toward = sorted[0]?.figure
      if (!toward) break
      const target = toward
      const now = between(acting, target)
      if (!rule.upTo && now <= rule.n) chosen = { at: acting.position, cost: 0 }
      else
        chosen = best(squares, (c) => {
          const d = between(at(c), target)
          // In range and in Line of Sight first: a square behind a wall does not help the attack after
          const seen = sight(board, at(c), target).clear ? 500 : 0
          return d <= rule.n ? 1000 + seen + (rule.upTo ? d : 0) : -d
        })
      break
    }
    case 'putMost': {
      const pool = (rule.who === 'opponent' ? opponents : rule.who === 'ally' ? alliesOf(board, acting) : board.figures)
        .filter((f) => f.id !== acting.id)
        .filter((f) => (!rule.damaged || f.damage > 0) && (!rule.tag || !!f.tags?.includes(rule.tag)))
        .filter((f) => !rule.except || !(f.card ?? f.name).toLowerCase().startsWith(rule.except))
      if (!pool.length) return undefined
      chosen = best(
        squares.filter((s) => rule.spaces === undefined || s.cost <= rule.spaces),
        (c) =>
          pool.filter((f) => between(at(c), f) <= rule.n && (rule.n !== SOI || sight(board, at(c), f, true).clear))
            .length,
      )
      break
    }
    case 'towardsMostTagged': {
      const tagged = board.figures.filter((f) => f.tags?.includes(rule.tag))
      const count = (o: BoardFigure) =>
        tagged.filter((t) => between(t, o) <= SOI && sight(board, t, o, true).clear).length
      toward = byDistance(acting, opponents)
        .filter((o) => count(o.figure) > 0)
        .sort((a, b) => count(b.figure) - count(a.figure) || a.figure.initiative - b.figure.initiative)[0]?.figure
      if (toward) {
        const target = toward
        chosen = best(
          squares.filter((s) => rule.spaces === undefined || s.cost <= rule.spaces),
          (c) => -between(at(c), target),
        )
      }
      break
    }
    case 'mostOpponents':
      chosen = best(
        squares.filter((s) => rule.n === undefined || s.cost <= rule.n),
        (c) => -opponents.reduce((sum, o) => sum + between(at(c), o), 0),
      )
      break
    case 'adjacentMany':
      chosen = best(squares, (c) => {
        const ranges = opponents.map((o) => between(at(c), o))
        return 100 * ranges.filter((d) => d <= 1).length - Math.min(...ranges, 99)
      })
      break
    case 'flee':
      chosen = best(
        squares.filter((s) => rule.n === undefined || s.cost <= rule.n),
        (c) => Math.min(...opponents.map((o) => between(at(c), o)), 99),
      )
      break
    case 'towardsToken': {
      const cells = (board.tokens ?? [])
        .filter((t) => t.kind === rule.token && (!rule.color || t.color === rule.color))
        .map((t) => t.at)
        .sort((a, b) => (between(acting, at(a)) - between(acting, at(b))) * (rule.farthest ? -1 : 1))
      const goal = cells[0]
      if (!goal) return undefined
      chosen = best(squares, (c) => -between(at(c), { ...acting, position: goal, size: 1 }))
      break
    }
    case 'away': {
      const target = board.figures.find((f) => f.id === previous?.id)
      if (!target) return undefined
      toward = target
      chosen = best(
        squares.filter((s) => s.cost <= rule.n),
        (c) => between(at(c), target),
      )
      break
    }
  }
  if (!chosen) return undefined
  if (chosen.at.x === acting.position.x && chosen.at.y === acting.position.y) return { kind: 'stay', at: chosen.at }
  return { kind: 'move', from: acting.position, to: chosen.at, cost: chosen.cost, toward: toward?.name, criterion }
}

/**
 * What the board suggests for each AI instruction of the turn, in order: the moves are played out
 * one after the other, so that an Attack after a MOVE is measured from where the figure ends.
 */
export function planTurn(texts: string[], context: TurnContext): Advice[][] {
  let acting = context.acting
  let previous: Candidate | undefined
  return texts.map((text, line) => {
    let part = 0
    return parseInstruction(text).flatMap((action): Advice[] => {
      if (action.kind === 'attack' && action.affect)
        return [{ ...attackAdvice(action, context.board, acting, undefined), kind: 'affect' }]
      if (action.kind === 'attack') {
        const advice = attackAdvice(action, context.board, acting, previous)
        const struck = context.struck?.[line]?.[part++]
        previous = struck ? { id: struck, name: struck, range: 0 } : (advice.target ?? previous)
        return [advice]
      }
      if (action.mover) {
        const mover = action.mover
        const allies = alliesOf(context.board, acting).filter((f) => f.id !== acting.id)
        const movers =
          mover.pick === 'allOthers'
            ? allies
            : byDistance(
                acting,
                allies.filter((f) => [f.card, f.name].some((n) => !!n && bare(n).startsWith(bare(mover.name)))),
              )
                .slice(0, 1)
                .map((o) => o.figure)
        const rule = action.rule
        if (rule.kind === 'warpBeside')
          return movers.flatMap((figure): Advice[] => {
            const taken = new Set(
              context.board.figures
                .filter((f) => f.id !== figure.id)
                .flatMap((f) => footprint(f.position, f.size).map(key)),
            )
            const opponents = opponentsOf(context.board, acting)
            const options = [...context.board.squares]
              .map((k) => {
                const [x, y] = k.split(',').map(Number) as [number, number]
                return { ...figure, position: { x, y } }
              })
              .filter(
                (f) =>
                  between(acting, f) <= rule.n &&
                  footprint(f.position, f.size).every(
                    (c) =>
                      context.board.squares.has(key(c)) &&
                      !taken.has(key(c)) &&
                      context.board.terrain?.get(key(c)) !== 'obstructing',
                  ),
              )
            const score = (f: BoardFigure) =>
              rule.closeTo === 'self' ? between(figure, f) : opponents.reduce((sum, o) => sum + between(f, o), 0)
            const chosen = options.sort((a, b) => score(a) - score(b))[0]
            return chosen
              ? [
                  {
                    kind: 'move',
                    from: figure.position,
                    to: chosen.position,
                    cost: 0,
                    mover: { id: figure.id, name: figure.name },
                  },
                ]
              : []
          })
        return movers.flatMap((figure): Advice[] => {
          const advice = moveAdvice(action.rule, { ...context, movement: action.spaces }, figure, previous)
          return advice?.kind === 'move' ? [{ ...advice, mover: { id: figure.id, name: figure.name } }] : []
        })
      }
      const advice = moveAdvice(action.rule, context, acting, previous)
      if (!advice) return []
      if (advice.kind === 'move') {
        acting = { ...acting, position: advice.to }
        context = {
          ...context,
          board: { ...context.board, figures: context.board.figures.map((f) => (f.id === acting.id ? acting : f)) },
        }
      }
      return [advice]
    })
  })
}
