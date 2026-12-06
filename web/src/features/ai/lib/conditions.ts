import { between, climb, key, inReach, reachable, sight, type Board, type BoardFigure } from './grid'

/** SOI has a base Range of 4 (rulebook p. 43). */
export const SOI = 4
/** Line of Sight is not known: any figure on the revealed board counts. */
const ANYWHERE = 999

/** An AI condition the helper can answer from the positions on the board. */
export type Condition =
  | { kind: 'always' }
  /** At least `count` opponents within `max` squares (and at least `min` away), seen when `sight` says so. */
  | { kind: 'opponentsWithin'; max: number; min: number; count: number; sight?: 'attack' | 'soi'; reach?: boolean }
  /** An opponent within `range` after a move of the figure's Movement (a Reach unless `ranged`). */
  | { kind: 'moveAndAttack'; range: number; ranged?: boolean; spaces?: boolean; count?: number }
  /** Another ally within SOI, or within `max` spaces (with Damage when `damaged`). */
  | { kind: 'allyWithin'; damaged: boolean; max?: number }
  /** Can it get closer to an ally (or to an opponent)? */
  | { kind: 'moveTowardsAlly'; who?: 'opponent' }
  /** Can it move at all? */
  | { kind: 'canMove' }
  /** Can it move to put an ally within SOI? */
  | { kind: 'moveToAlly'; who?: Who }
  /** An opponent adjacent to an ally within SOI. */
  | { kind: 'opponentNearAlly' }
  /** At least `min` Damage (1 when not given). */
  | { kind: 'hasDamage'; min?: number }
  /** Damage of half its maximum HP or more. */
  | { kind: 'halfDamage' }
  /** Flanking an opponent now, or after a move (`move`): opposite an ally adjacent to it (rulebook p. 50). */
  | { kind: 'flanking'; move?: boolean }
  /** Every one of them ("an opponent adjacent and an ally within 6 spaces"). */
  | { kind: 'all'; conditions: Condition[] }
  /**
   * A figure within SOI with (or without) an Effect: any Effect when `effect` is not given. `who`:
   * any figure (the acting one too), another ally, or an opponent.
   */
  | { kind: 'effectWithin'; who: 'figure' | 'ally' | 'opponent'; effect?: string; has: boolean }
  /** A figure of this name or Tag ("TYPE:SICKLE") on the board (another than the acting one when `other`). */
  | { kind: 'onBoard'; who: Who; on: boolean; other?: boolean }
  /** An ally of this name or Tag within SOI. */
  | { kind: 'allyNamedWithin'; who: Who }
  /** An opponent adjacent to the figure of this name. */
  | { kind: 'opponentAdjacentTo'; who: Who }
  /** This step's instructions have not been given to the figure yet this Encounter. */
  | { kind: 'abilityUnused' }
  /** The acting figure is (or is not) Burrowed, Latched… (an Effect the GM puts on the figure). */
  | { kind: 'selfEffect'; effect: string; has: boolean }
  /** Tokens on its card ("itlum-shard"), between `min` and `max`. */
  | { kind: 'cardTokens'; token: string; min: number; max?: number }
  /** A token of this kind on the board (on a square no figure occupies when `free`). */
  | { kind: 'tokenOnBoard'; token: string; free?: boolean; color?: string }
  /** The acting figure (Burrowed) shares a space with an opponent. */
  | { kind: 'underOpponent' }
  /** A LEAP of `n` (straight orthogonal line, stopped by Obstructing Terrain) can end on an opponent. */
  | { kind: 'leapOnto'; n: number }
  /** A token of this kind within SOI. */
  | { kind: 'tokenWithin'; token: string }
  /** At least `count` opponents within SOI in or adjacent to a square with a token of this kind. */
  | { kind: 'opponentsNearToken'; token: string; count: number }

/** A figure named by the card: by the name of its Combatant Card, or by a Tag. */
export type Who = { name: string } | { tag: string }

const matches = (f: BoardFigure, who: Who) =>
  'tag' in who
    ? !!f.tags?.includes(who.tag)
    : (f.card ?? f.name).toLowerCase() === who.name || f.name.toLowerCase().startsWith(who.name)

const whoName = (who: Who) =>
  'tag' in who
    ? who.tag.startsWith('TYPE:')
      ? `${capitalize(who.tag.slice(5).toLowerCase())} Type`
      : who.tag
          .split(' ')
          .map((w) => capitalize(w.toLowerCase()))
          .join(' ')
    : who.name.split(' ').map(capitalize).join(' ')

/** "sickle type combatant" → TYPE:SICKLE; "encounter esper" → OPPOSING ESPER; else a card name. */
const whoOf = (text: string): Who => {
  const type = /^(\w+) type combatant$/.exec(text)
  if (type) return { tag: `TYPE:${type[1]!.toUpperCase()}` }
  if (text === 'encounter esper') return { tag: 'OPPOSING ESPER' }
  return { name: text }
}

/** The Effects of the rules (packs/um1/rules.json), as the cards name them. */
export const EFFECTS = [
  'barrier',
  'condemn',
  'courage',
  'darkness',
  'disease',
  'haste',
  'nemesis',
  'paralyze',
  'poison',
  'tether',
  'wilt',
]
const effectWord = new RegExp(`^(${EFFECTS.join('|')})$`)

const word = /(?:range|reach)\s*(\d+)/

/** Reads the printed condition ("Is there an opponent within Range 4?"); undefined when not understood. */
export function parseCondition(text: string): Condition | undefined {
  // "op onent": a frequent OCR slip on the cards.
  const t = text
    .toLowerCase()
    .replace(/\s+/g, ' ')
    .replace(/op ?onent/g, 'opponent')
    .trim()
  if (/^otherwise/.test(t)) return { kind: 'always' }
  // "…and this Ability hasn't been used (this Encounter)?": the rest, and the step not played yet
  const unused = /^(.*?),? and this ability (?:hasn't|has not) been used(?: this encounter)?\??$/.exec(t)
  if (unused) {
    const [first, ...more] = unused[1]!.split(/, /)
    const parts = [parseCondition(`${first}?`)]
    for (const m of more) {
      const damage = /^this figure has at least (\d+) damage$/.exec(m)
      parts.push(damage ? { kind: 'hasDamage', min: Number(damage[1]) } : undefined)
    }
    if (parts.some((c) => !c)) return undefined
    return { kind: 'all', conditions: [...(parts as Condition[]), { kind: 'abilityUnused' }] }
  }
  if (/^can [^?]*move and attack an opponent( within (range|reach) \d+)?\??$/.test(t)) {
    const m = word.exec(t)
    return m?.[0].startsWith('range')
      ? { kind: 'moveAndAttack', range: Number(m[1]), ranged: true }
      : { kind: 'moveAndAttack', range: m ? Number(m[1]) : 1 }
  }
  if (/^can [^?]*move (to be )?adjacent to an opponent\??$/.test(t)) return { kind: 'moveAndAttack', range: 1 }
  // "Can it Move to put an opponent within 3 spaces?": a count of spaces, no Line of Sight
  const spaces = /^can [^?]*move to put an opponent within (\d+) spaces?\??$/.exec(t)
  if (spaces) return { kind: 'moveAndAttack', range: Number(spaces[1]), ranged: true, spaces: true }
  // "Is another ally within SOI?", "Is there an ally with Damage within SOI?", "… within 6 spaces?"
  const ally = /^is (?:there )?(?:another|an) ally (with damage )?within (soi|(\d+) spaces)( with damage)?\??$/.exec(t)
  if (ally)
    return ally[3]
      ? { kind: 'allyWithin', damaged: !!(ally[1] || ally[4]), max: Number(ally[3]) }
      : { kind: 'allyWithin', damaged: !!(ally[1] || ally[4]) }
  const adjacentAndAlly = /^is there an opponent adjacent and an ally within (\d+) spaces\??$/.exec(t)
  if (adjacentAndAlly)
    return {
      kind: 'all',
      conditions: [
        { kind: 'opponentsWithin', max: 1, min: 0, count: 1 },
        { kind: 'allyWithin', damaged: false, max: Number(adjacentAndAlly[1]) },
      ],
    }
  if (/^is there another ally and an opponent within soi\??$/.test(t))
    return {
      kind: 'all',
      conditions: [
        { kind: 'allyWithin', damaged: false },
        { kind: 'opponentsWithin', max: SOI, min: 0, count: 1, sight: 'soi' },
      ],
    }
  if (/^is there an opponent adjacent to an ally within soi\??$/.test(t)) return { kind: 'opponentNearAlly' }
  const damageOrMore = /^does [^?]* have (\d+) damage or more\??$/.exec(t)
  if (damageOrMore) return { kind: 'hasDamage', min: Number(damageOrMore[1]) }
  if (/^can [^?]*move and attack multiple opponents\??$/.test(t)) return { kind: 'moveAndAttack', range: 1, count: 2 }
  if (/^can [^?]*move towards an opponent\??$/.test(t)) return { kind: 'moveTowardsAlly', who: 'opponent' }
  if (/^can [^?]*move to put at least one ally within soi\??$/.test(t)) return { kind: 'moveToAlly' }
  if (/^can [a-z' -]*move\??$/.test(t)) return { kind: 'canMove' }
  if (/^can [^?]*move towards an ally\??$/.test(t)) return { kind: 'moveTowardsAlly' }
  if (/^does [^?]* have damage\??$/.test(t)) return { kind: 'hasDamage' }
  if (/^it has damage equal to half its health or more\??$/.test(t)) return { kind: 'halfDamage' }
  if (/^is [^?]+ flanking an opponent\??$/.test(t)) return { kind: 'flanking' }
  if (/^can [^?]+ move and flank an opponent\??$/.test(t)) return { kind: 'flanking', move: true }
  // "Is there a figure within SOI with an Effect?", "Is there another ally within SOI without Barrier?"
  const effect =
    /^is there (?:a|an|another) (figure|ally|opponent) (?:within soi )?(with|without) (an effect|\w+)(?: within soi)?\??$/.exec(
      t,
    )
  if (effect && /within soi/.test(t)) {
    const [, who, has, what] = effect as unknown as [string, 'figure' | 'ally' | 'opponent', string, string]
    if (what === 'an effect') return { kind: 'effectWithin', who, has: has === 'with' }
    if (effectWord.test(what)) return { kind: 'effectWithin', who, effect: what, has: has === 'with' }
  }
  // Figures named by the card, or by their Type
  const onCard = /^is (?:the )?([a-z' -]+?) on its combatant card\??$/.exec(t)
  if (onCard) return { kind: 'onBoard', who: whoOf(onCard[1]!), on: false }
  const esper = /^is the encounter esper (alive on|not on) the board\??$/.exec(t)
  if (esper) return { kind: 'onBoard', who: whoOf('encounter esper'), on: esper[1] === 'alive on' }
  const another = /^is there another ([a-z' -]+?) on the board\??$/.exec(t)
  if (another) return { kind: 'onBoard', who: whoOf(another[1]!), on: true, other: true }
  const namedWithin = /^is there an? ([a-z' -]+?) within soi\??$/.exec(t)
  if (namedWithin && !/^(opponent|ally|figure|adventurer)$/.test(namedWithin[1]!))
    return { kind: 'allyNamedWithin', who: whoOf(namedWithin[1]!) }
  const adjacentTo = /^is there an opponent adjacent to ([a-z' -]+?)\??$/.exec(t)
  if (adjacentTo && !/\b(an?|ally|the|it)\b/.test(adjacentTo[1]!))
    return { kind: 'opponentAdjacentTo', who: whoOf(adjacentTo[1]!) }
  const moveToTyped = /^can it move to put an ally ([a-z' -]+?) within soi\??$/.exec(t)
  if (moveToTyped) return { kind: 'moveToAlly', who: whoOf(moveToTyped[1]!) }
  // What lies on the figure, its card and the board
  const own = /^is (?:the |this )?[^?]*? (un-burrowed|not burrowed|burrowed|latched onto an opponent)\??$/.exec(t)
  if (own && !/\band\b/.test(t))
    return own[1] === 'latched onto an opponent'
      ? { kind: 'selfEffect', effect: 'latched', has: true }
      : { kind: 'selfEffect', effect: 'burrowed', has: own[1] === 'burrowed' }
  const soiNotBurrowed = /^is there an opponent within soi and [^?]* is not burrowed\??$/.test(t)
  if (soiNotBurrowed)
    return {
      kind: 'all',
      conditions: [
        { kind: 'opponentsWithin', max: SOI, min: 0, count: 1, sight: 'soi' },
        { kind: 'selfEffect', effect: 'burrowed', has: false },
      ],
    }
  if (/^does it have zero itlum shard tokens\??$/.test(t))
    return { kind: 'cardTokens', token: 'itlum-shard', min: 0, max: 0 }
  const shards = /^it has (\d+) itlum shard tokens\??$/.exec(t)
  if (shards) return { kind: 'cardTokens', token: 'itlum-shard', min: Number(shards[1]), max: Number(shards[1]) }
  const shardAndRange = /^does it have an itlum shard token and an opponent within range (\d+)\??$/.exec(t)
  if (shardAndRange)
    return {
      kind: 'all',
      conditions: [
        { kind: 'cardTokens', token: 'itlum-shard', min: 1 },
        { kind: 'opponentsWithin', max: Number(shardAndRange[1]), min: 0, count: 1, sight: 'attack' },
      ],
    }
  const colored = /^is the (\w+) (objective|exit) token on the board\??$/.exec(t)
  if (colored) return { kind: 'tokenOnBoard', token: colored[2]!, color: colored[1]! }
  if (/^is [^?]+ burrowed and underneath an opponent\??$/.test(t))
    return {
      kind: 'all',
      conditions: [{ kind: 'selfEffect', effect: 'burrowed', has: true }, { kind: 'underOpponent' }],
    }
  const leap = /^can [^?]+ leap (\d+) to a space an opponent occupies\??$/.exec(t)
  if (leap) return { kind: 'leapOnto', n: Number(leap[1]) }
  const anyTokens = /^are there any (\w+) tokens on the board\??$/.exec(t)
  if (anyTokens) return { kind: 'tokenOnBoard', token: anyTokens[1]!.replace(/s$/, '') }
  const freeToken = /^is there an unoccupied space with an? (\w+) token\??$/.exec(t)
  if (freeToken) return { kind: 'tokenOnBoard', token: freeToken[1]!, free: true }
  const andToken = /^is an opponent and an? (\w+) token within soi\??$/.exec(t)
  if (andToken)
    return {
      kind: 'all',
      conditions: [
        { kind: 'opponentsWithin', max: SOI, min: 0, count: 1, sight: 'soi' },
        { kind: 'tokenWithin', token: andToken[1]! },
      ],
    }
  const nearToken =
    /^is there (an|more than one) opponent in or adjacent to a space containing an? (\w+) token,? within soi\??$/.exec(
      t,
    )
  if (nearToken) return { kind: 'opponentsNearToken', token: nearToken[2]!, count: nearToken[1] === 'an' ? 1 : 2 }
  // Anything with a second clause or a criterion the board does not show is left to the GM.
  if (!/opponent/.test(t) || /\band\b|\bally\b|token|esper|effect|barrier|damage|health/.test(t)) return undefined
  const count = /more than one/.test(t) ? 2 : 1
  const min = /non-adjacent/.test(t) ? 2 : 0
  if (/adjacent\??$|^is there (an|more than one) adjacent opponent\??$/.test(t))
    return { kind: 'opponentsWithin', max: 1, min, count }
  const m = word.exec(t)
  // Within Range is also within Line of Sight (rulebook p. 274)
  if (m)
    return m[0].startsWith('reach')
      ? { kind: 'opponentsWithin', max: Number(m[1]), min, count, sight: 'attack', reach: true }
      : { kind: 'opponentsWithin', max: Number(m[1]), min, count, sight: 'attack' }
  if (/within soi/.test(t)) return { kind: 'opponentsWithin', max: SOI, min, count, sight: 'soi' }
  if (/line of sight/.test(t)) return { kind: 'opponentsWithin', max: ANYWHERE, min, count, sight: 'attack' }
  return undefined
}

/** Why the helper suggests an answer: an i18n key under `ai.` and its arguments. */
export interface Reason {
  key: string
  args: Record<string, string | number>
}

export interface Suggestion {
  answer: boolean
  reason: Reason
}

export const opponentsOf = (board: Board, figure: BoardFigure) => board.figures.filter((f) => f.side !== figure.side)
export const alliesOf = (board: Board, figure: BoardFigure) =>
  board.figures.filter((f) => f.side === figure.side && f.id !== figure.id)

/** Figures sorted nearest first, then by initiative. */
export function byDistance(from: BoardFigure, figures: BoardFigure[]) {
  return figures
    .map((f) => ({ figure: f, range: between(from, f) }))
    .sort((a, b) => a.range - b.range || a.figure.initiative - b.figure.initiative)
}

const capitalize = (value: string) => value.charAt(0).toUpperCase() + value.slice(1)

const listed = (items: { figure: BoardFigure; range: number }[]) =>
  items.map((i) => `${i.figure.name} (${i.range})`).join(', ')

/** "itlum-shard" → "Itlum Shard". */
const tokenName = (id: string) => id.split('-').map(capitalize).join(' ')

/** Squares a figure covers. */
const cellsOf = (f: BoardFigure) => {
  const out: string[] = []
  for (let dx = 0; dx < f.size; dx++)
    for (let dy = 0; dy < f.size; dy++) out.push(key({ x: f.position.x + dx, y: f.position.y + dy }))
  return out
}

const tokenCells = (board: Board, kind: string) => (board.tokens ?? []).filter((k) => k.kind === kind).map((k) => k.at)

/** A square as a figure, to measure Range and Line of Sight to it. */
const spot = (at: { x: number; y: number }): BoardFigure => ({
  id: `square:${key(at)}`,
  name: key(at),
  side: 'token',
  position: at,
  size: 1,
  damage: 0,
  initiative: 0,
})

/** The answer the positions give, or undefined when the helper cannot tell. */
export function suggest(
  condition: Condition,
  board: Board,
  acting: BoardFigure,
  movement: number | undefined,
  /** What the board does not show: whether this step was already played this Encounter. */
  context: { abilityUsed?: boolean } = {},
): Suggestion | undefined {
  switch (condition.kind) {
    case 'onBoard': {
      const found = board.figures.filter((f) => matches(f, condition.who) && (!condition.other || f.id !== acting.id))
      const name = whoName(condition.who)
      return {
        answer: !!found.length === condition.on,
        reason: found.length
          ? { key: 'namedOnBoard', args: { name, list: found.map((f) => f.name).join(', ') } }
          : { key: 'namedNotOnBoard', args: { name } },
      }
    }
    case 'allyNamedWithin': {
      const near = byDistance(acting, alliesOf(board, acting)).filter(
        (o) => matches(o.figure, condition.who) && o.range <= SOI && sight(board, acting, o.figure, true).clear,
      )
      const name = whoName(condition.who)
      return near.length
        ? { answer: true, reason: { key: 'within', args: { list: listed(near) } } }
        : { answer: false, reason: { key: 'namedNotWithin', args: { name } } }
    }
    case 'opponentAdjacentTo': {
      const named = board.figures.filter((f) => matches(f, condition.who))
      const name = whoName(condition.who)
      if (!named.length) return { answer: false, reason: { key: 'namedNotOnBoard', args: { name } } }
      const next = opponentsOf(board, acting).filter((o) =>
        named.some((n) => between(n, o) === 1 && climb(board, n, o) <= 1),
      )
      return next.length
        ? { answer: true, reason: { key: 'adjacentToNamed', args: { name, list: next.map((f) => f.name).join(', ') } } }
        : { answer: false, reason: { key: 'noneAdjacentToNamed', args: { name } } }
    }
    case 'abilityUnused':
      return context.abilityUsed === undefined
        ? undefined
        : {
            answer: !context.abilityUsed,
            reason: { key: context.abilityUsed ? 'abilityUsed' : 'abilityUnused', args: {} },
          }
    case 'always':
      return undefined
    case 'hasDamage':
      return { answer: acting.damage >= (condition.min ?? 1), reason: { key: 'damage', args: { n: acting.damage } } }
    case 'halfDamage':
      if (!acting.health) return undefined
      return {
        answer: acting.damage * 2 >= acting.health,
        reason: { key: 'damageOf', args: { n: acting.damage, max: acting.health } },
      }
    case 'flanking': {
      if (condition.move && movement === undefined) return undefined
      const allies = alliesOf(board, acting).filter((f) => f.id !== acting.id && f.size === 1)
      const spots = new Map<string, string>()
      for (const o of opponentsOf(board, acting).filter((f) => f.size === 1))
        for (const a of allies.filter((f) => between(f, o) === 1))
          spots.set(key({ x: 2 * o.position.x - a.position.x, y: 2 * o.position.y - a.position.y }), o.name)
      const options = condition.move
        ? reachable(board, acting, movement!).map((s) => key(s.at))
        : [key(acting.position)]
      const found = options.find((k) => spots.has(k))
      return found
        ? { answer: true, reason: { key: 'flanks', args: { name: spots.get(found)! } } }
        : { answer: false, reason: { key: 'noFlank', args: {} } }
    }
    case 'all': {
      const each = condition.conditions.map((c) => suggest(c, board, acting, movement, context))
      if (each.some((s) => !s)) return undefined
      return each.find((s) => !s!.answer) ?? each[0]
    }
    case 'canMove': {
      if (movement === undefined) return undefined
      const own = key(acting.position)
      const can = reachable(board, acting, movement).some((s) => key(s.at) !== own)
      return { answer: can, reason: { key: can ? 'canMove' : 'cannotMove', args: {} } }
    }
    case 'moveToAlly': {
      if (movement === undefined) return undefined
      const allies = alliesOf(board, acting).filter((a) => !condition.who || matches(a, condition.who))
      if (!allies.length) return { answer: false, reason: { key: 'noAlly', args: {} } }
      const can = reachable(board, acting, movement).some((s) => {
        const there = { ...acting, position: s.at }
        return allies.some((a) => between(there, a) <= SOI && sight(board, there, a, true).clear)
      })
      return { answer: can, reason: { key: can ? 'allyReachable' : 'allyUnreachable', args: {} } }
    }
    case 'opponentNearAlly': {
      const opponents = opponentsOf(board, acting)
      const near = byDistance(acting, alliesOf(board, acting)).filter(
        (o) =>
          o.range <= SOI &&
          sight(board, acting, o.figure, true).clear &&
          opponents.some((p) => between(o.figure, p) === 1 && climb(board, o.figure, p) <= 1),
      )
      return near.length
        ? { answer: true, reason: { key: 'opponentNearAlly', args: { list: listed(near) } } }
        : { answer: false, reason: { key: 'noOpponentNearAlly', args: {} } }
    }
    case 'opponentsWithin': {
      const all = byDistance(acting, opponentsOf(board, acting))
      if (!all.length) return { answer: false, reason: { key: 'noOpponent', args: {} } }
      const seen = (o: BoardFigure) => !condition.sight || sight(board, acting, o, condition.sight === 'soi').clear
      // Side by side, figures are Adjacent only with an Elevation change of 1 or less (rulebook p. 22)
      // Reach shrinks by 1 for each Elevation change beyond 1 (rulebook p. 301)
      const adjacent = (o: BoardFigure) =>
        condition.reach ? inReach(board, acting, o, condition.max) : condition.max !== 1 || climb(board, acting, o) <= 1
      const within = all.filter(
        (o) => o.range <= condition.max && o.range >= condition.min && seen(o.figure) && adjacent(o.figure),
      )
      if (within.length >= condition.count)
        return { answer: true, reason: { key: 'within', args: { list: listed(within) } } }
      const hidden = all.filter((o) => o.range <= condition.max && o.range >= condition.min && !seen(o.figure))
      if (hidden.length) return { answer: false, reason: { key: 'unseen', args: { list: listed(hidden) } } }
      const nearest = all[0]!
      return { answer: false, reason: { key: 'nearest', args: { name: nearest.figure.name, n: nearest.range } } }
    }
    case 'selfEffect': {
      const has = (acting.effects ?? []).includes(condition.effect)
      const effect = capitalize(condition.effect)
      return {
        answer: has === condition.has,
        reason: { key: has ? 'ownEffect' : 'noOwnEffect', args: { effect } },
      }
    }
    case 'cardTokens': {
      const n = acting.tokens?.[condition.token] ?? 0
      return {
        answer: n >= condition.min && (condition.max === undefined || n <= condition.max),
        reason: { key: 'cardTokens', args: { n, token: tokenName(condition.token) } },
      }
    }
    case 'tokenOnBoard': {
      const taken = new Set(board.figures.flatMap((f) => cellsOf(f)))
      const found = (board.tokens ?? []).filter(
        (k) =>
          k.kind === condition.token &&
          (!condition.free || !taken.has(key(k.at))) &&
          (!condition.color || k.color === condition.color),
      )
      const token = (condition.color ? `${capitalize(condition.color)} ` : '') + tokenName(condition.token)
      return found.length
        ? { answer: true, reason: { key: 'tokensOnBoard', args: { n: found.length, token } } }
        : { answer: false, reason: { key: 'noTokenOnBoard', args: { token } } }
    }
    case 'underOpponent': {
      const mine = new Set(cellsOf(acting))
      const over = opponentsOf(board, acting).find((o) => cellsOf(o).some((c) => mine.has(c)))
      return over
        ? { answer: true, reason: { key: 'underOpponent', args: { name: over.name } } }
        : { answer: false, reason: { key: 'notUnderOpponent', args: {} } }
    }
    case 'leapOnto': {
      // Same size or smaller (rulebook, LEAP)
      const landed = (at: { x: number; y: number }) => {
        const mine = new Set(cellsOf({ ...acting, position: at }))
        return opponentsOf(board, acting).find((o) => o.size <= acting.size && cellsOf(o).some((c) => mine.has(c)))
      }
      for (const [dx, dy] of [
        [1, 0],
        [-1, 0],
        [0, 1],
        [0, -1],
      ] as const)
        for (let n = 1; n <= condition.n; n++) {
          const at = { x: acting.position.x + dx * n, y: acting.position.y + dy * n }
          if (
            cellsOf({ ...acting, position: at }).some(
              (c) => !board.squares.has(c) || board.terrain?.get(c) === 'obstructing',
            )
          )
            break
          const o = landed(at)
          if (o) return { answer: true, reason: { key: 'leapOnto', args: { name: o.name, n } } }
        }
      return { answer: false, reason: { key: 'noLeapOnto', args: {} } }
    }
    case 'tokenWithin': {
      const token = tokenName(condition.token)
      const near = tokenCells(board, condition.token)
        .map((at) => ({ at, range: between(acting, spot(at)) }))
        .filter((c) => c.range <= SOI && sight(board, acting, spot(c.at), true).clear)
        .sort((a, b) => a.range - b.range)
      return near.length
        ? { answer: true, reason: { key: 'tokenWithin', args: { token, n: near[0]!.range } } }
        : { answer: false, reason: { key: 'noTokenWithin', args: { token } } }
    }
    case 'opponentsNearToken': {
      const cells = tokenCells(board, condition.token)
      const near = byDistance(acting, opponentsOf(board, acting)).filter(
        (o) =>
          o.range <= SOI &&
          sight(board, acting, o.figure, true).clear &&
          cells.some((at) => between(o.figure, spot(at)) <= 1),
      )
      const token = tokenName(condition.token)
      return near.length >= condition.count
        ? { answer: true, reason: { key: 'opponentsNearToken', args: { token, list: listed(near) } } }
        : near.length
          ? { answer: false, reason: { key: 'opponentsNearToken', args: { token, list: listed(near) } } }
          : { answer: false, reason: { key: 'noOpponentNearToken', args: { token } } }
    }
    case 'effectWithin': {
      const pool =
        condition.who === 'figure'
          ? board.figures
          : condition.who === 'ally'
            ? alliesOf(board, acting)
            : opponentsOf(board, acting)
      const holds = (f: BoardFigure) => {
        const effects = f.effects ?? []
        const has = condition.effect ? effects.includes(condition.effect) : effects.length > 0
        return has === condition.has
      }
      const near = byDistance(acting, pool).filter(
        (o) => o.range <= SOI && (o.figure.id === acting.id || sight(board, acting, o.figure, true).clear),
      )
      const found = near.filter((o) => holds(o.figure))
      const effect = condition.effect ? capitalize(condition.effect) : ''
      const any = condition.effect ? '' : 'Any'
      if (found.length)
        return {
          answer: true,
          reason: { key: `${condition.has ? 'with' : 'without'}${any}Effect`, args: { effect, list: listed(found) } },
        }
      return {
        answer: false,
        reason: { key: `none${condition.has ? 'With' : 'Without'}${any}Effect`, args: { effect } },
      }
    }
    case 'moveAndAttack': {
      if (movement === undefined) return undefined
      const opponents = opponentsOf(board, acting)
      if (!opponents.length) return { answer: false, reason: { key: 'noOpponent', args: {} } }
      const squares = reachable(board, acting, movement)
      // From a square it can reach, within range and in Line of Sight
      const reached = byDistance(acting, opponents).filter((o) =>
        squares.some((s) => {
          const there = { ...acting, position: s.at }
          const near = condition.ranged
            ? between(there, o.figure) <= condition.range
            : inReach(board, there, o.figure, condition.range)
          return near && (condition.spaces || sight(board, there, o.figure).clear)
        }),
      )
      if (reached.length >= (condition.count ?? 1))
        return {
          answer: true,
          reason: { key: 'reachable', args: { list: listed(reached), movement, range: condition.range } },
        }
      return { answer: false, reason: { key: 'outOfReach', args: { movement, range: condition.range } } }
    }
    case 'allyWithin': {
      const near = byDistance(acting, alliesOf(board, acting)).filter(
        (o) =>
          (condition.max !== undefined
            ? o.range <= condition.max
            : o.range <= SOI && sight(board, acting, o.figure, true).clear) &&
          (!condition.damaged || o.figure.damage > 0),
      )
      const key = condition.damaged ? 'Damaged' : ''
      return near.length
        ? { answer: true, reason: { key: `ally${key}Near`, args: { list: listed(near) } } }
        : { answer: false, reason: { key: `noAlly${key}Near`, args: {} } }
    }
    case 'moveTowardsAlly': {
      if (movement === undefined) return undefined
      const opponent = condition.who === 'opponent'
      const allies = opponent ? opponentsOf(board, acting) : alliesOf(board, acting)
      if (!allies.length) return { answer: false, reason: { key: opponent ? 'noOpponent' : 'noAlly', args: {} } }
      const squares = reachable(board, acting, movement)
      const closer = allies.some((a) =>
        squares.some((s) => between({ ...acting, position: s.at }, a) < between(acting, a)),
      )
      const who = opponent ? 'opponent' : 'ally'
      return { answer: closer, reason: { key: `${who}${closer ? 'Closer' : 'Blocked'}`, args: {} } }
    }
  }
}
