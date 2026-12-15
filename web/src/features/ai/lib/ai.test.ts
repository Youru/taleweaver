import { describe, expect, it } from 'vitest'
import { abilityUsed } from './advice'
import { parseCondition, suggest } from './conditions'
import {
  inReach,
  lineCells,
  printedElevation,
  printedTerrain,
  range,
  rangedTargets,
  reachable,
  rotate,
  sight,
  terrainOf,
  type Board,
  type BoardFigure,
  type Terrain,
} from './grid'
import { parseInstruction, planTurn } from './instructions'

/** A 12×6 board (two tiles) with nothing on it. */
function board(...figures: BoardFigure[]): Board {
  const squares = new Set<string>()
  for (let x = 0; x < 12; x++) for (let y = 0; y < 6; y++) squares.add(`${x},${y}`)
  return { squares, figures }
}

let order = 0
const fig = (id: string, side: BoardFigure['side'], x: number, y: number, extra: Partial<BoardFigure> = {}) => ({
  id,
  name: id,
  side,
  position: { x, y },
  size: 1,
  damage: 0,
  initiative: order++,
  ...extra,
})

describe('range', () => {
  it('counts diagonals, base to base for large figures', () => {
    expect(range({ x: 0, y: 0 }, 1, { x: 3, y: 2 }, 1)).toBe(3)
    expect(range({ x: 0, y: 0 }, 2, { x: 2, y: 1 }, 1)).toBe(1)
  })
})

describe('reachable', () => {
  it('moves orthogonally, never through an opponent, never stopping on an ally', () => {
    const sickle = fig('sickle-1', 'combatant', 0, 0)
    const rook = fig('adventurer:Rook', 'adventurer', 1, 0)
    const ally = fig('sickle-2', 'combatant', 0, 1)
    const squares = reachable(board(sickle, rook, ally), sickle, 2)
    const at = squares.map((s) => `${s.at.x},${s.at.y}`)
    expect(at).not.toContain('1,0')
    expect(at).not.toContain('0,1')
    // Through the ally: leaving its square costs 2, so (0,2) needs 3 and (1,1) needs 3 as well.
    expect(at).toEqual(['0,0'])
  })

  it('counts each step for 1 on open ground', () => {
    const sickle = fig('sickle-1', 'combatant', 5, 2)
    const squares = reachable(board(sickle), sickle, 2)
    expect(squares.find((s) => s.at.x === 6 && s.at.y === 3)?.cost).toBe(2)
    expect(squares.some((s) => s.at.x === 7 && s.at.y === 3)).toBe(false)
  })

  it('with FLIGHT, flies over opponents and Hindering Terrain but never lands on Dangerous Terrain', () => {
    const rook = fig('adventurer:Rook', 'adventurer', 0, 0)
    const sickle = fig('sickle-1', 'combatant', 1, 0)
    const b: Board = {
      ...board(rook, sickle),
      terrain: new Map<string, Terrain>([
        ['2,0', 'dangerous'],
        ['0,1', 'hindering'],
      ]),
    }
    const walking = reachable(b, rook, 3).map((s) => `${s.at.x},${s.at.y}`)
    expect(walking).not.toContain('3,0')
    const flying = reachable(b, rook, 3, { flight: true }).map((s) => `${s.at.x},${s.at.y}`)
    expect(flying).toContain('3,0')
    expect(flying).not.toContain('2,0')
    expect(flying).not.toContain('1,0')
    expect(flying).toContain('0,3')
  })
})

describe('conditions', () => {
  it('reads the usual wordings', () => {
    expect(parseCondition('Is there an opponent adjacent?')).toEqual({
      kind: 'opponentsWithin',
      max: 1,
      min: 0,
      count: 1,
    })
    expect(parseCondition('Is there more than one opponent adjacent?')).toMatchObject({ count: 2 })
    expect(parseCondition('Is there an opponent within Range 4?')).toMatchObject({ max: 4 })
    expect(parseCondition('Is there a non-adjacent opponent within Range 8?')).toMatchObject({ min: 2, max: 8 })
    expect(parseCondition('Is there an opponent within SOI?')).toMatchObject({ max: 4 })
    expect(parseCondition('Can it Move and Attack an opponent within Reach 2?')).toEqual({
      kind: 'moveAndAttack',
      range: 2,
    })
    expect(parseCondition('Can the Enslaved Spirit Move and Attack an opponent?')).toEqual({
      kind: 'moveAndAttack',
      range: 1,
    })
    expect(parseCondition('Is there an adjacent opponent?')).toMatchObject({ kind: 'opponentsWithin', max: 1 })
    expect(parseCondition('Can it Move to put an opponent within 3 spaces?')).toEqual({
      kind: 'moveAndAttack',
      range: 3,
      ranged: true,
      spaces: true,
    })
    expect(parseCondition('Is another ally within SOI?')).toEqual({ kind: 'allyWithin', damaged: false })
    expect(parseCondition('Is there another ally within SOI with Damage?')).toEqual({
      kind: 'allyWithin',
      damaged: true,
    })
    expect(parseCondition('Is there an ally with Damage within SOI?')).toEqual({ kind: 'allyWithin', damaged: true })
    expect(parseCondition('Is there an opponent adjacent and an ally within 6 spaces?')).toMatchObject({ kind: 'all' })
    expect(parseCondition('Does Eizzof have 5 Damage or more?')).toEqual({ kind: 'hasDamage', min: 5 })
    expect(parseCondition('Can it Move and Attack multiple opponents?')).toMatchObject({ count: 2 })
    expect(parseCondition('Can The Warden Move towards an opponent?')).toEqual({
      kind: 'moveTowardsAlly',
      who: 'opponent',
    })
    expect(parseCondition('Can Echo Move?')).toEqual({ kind: 'canMove' })
    expect(parseCondition('Can it Move to put at least one ally within SOI?')).toEqual({ kind: 'moveToAlly' })
    expect(parseCondition('Is there an opponent adjacent to an ally within SOI?')).toEqual({ kind: 'opponentNearAlly' })
    expect(parseCondition('Otherwise:')).toEqual({ kind: 'always' })
    expect(parseCondition('Is Alana Burrowed and underneath an opponent?')).toMatchObject({ kind: 'all' })
  })

  it('finds the figures the card names, by name or by Type', () => {
    const sickle = fig('sickle-1', 'combatant', 0, 0, { card: 'Cave Sickle', tags: ['TYPE:SICKLE'] })
    const drudge = fig('drudge-1', 'combatant', 2, 0, { card: 'Adlet Drudge', tags: ['TYPE:ADLET'] })
    const ozzir = fig('ozzir', 'combatant', 6, 6, { card: 'Ozzir' })
    const rook = fig('adventurer:Rook', 'adventurer', 6, 7)
    const b = board(sickle, drudge, ozzir, rook)
    const ask = (text: string, acting = sickle) => suggest(parseCondition(text)!, b, acting, 4)?.answer
    expect(ask('Is Ozzir on its Combatant Card?')).toBe(false)
    expect(ask('Is the Whimsie on its Combatant Card?')).toBe(true)
    expect(ask('Is the Encounter Esper alive on the board?')).toBe(false)
    expect(ask('Is the Encounter Esper not on the board?')).toBe(true)
    expect(ask('Is there another Sickle Type Combatant on the board?')).toBe(false)
    expect(ask('Is there another Sickle Type Combatant on the board?', drudge)).toBe(true)
    expect(ask('Is there an Adlet Drudge within SOI?')).toBe(true)
    expect(suggest(parseCondition('Is there an opponent adjacent to Ozzir?')!, b, sickle, 4)).toEqual({
      answer: true,
      reason: { key: 'adjacentToNamed', args: { name: 'Ozzir', list: 'adventurer:Rook' } },
    })
    expect(ask('Can it Move to put an ally Sickle Type Combatant within SOI?', drudge)).toBe(true)
    expect(ask('Can it Move to put an ally Adlet Type Combatant within SOI?', drudge)).toBe(false)
  })

  it('knows whether the step was played this Encounter', () => {
    const sickle = fig('sickle-1', 'combatant', 0, 0, { damage: 3 })
    const b = board(sickle, fig('adventurer:Rook', 'adventurer', 2, 0))
    const text =
      'Is there an opponent within SOI, this figure has at least 2 Damage, and this Ability has not been used this Encounter?'
    expect(parseCondition(text)?.kind).toBe('all')
    expect(suggest(parseCondition(text)!, b, sickle, 4)).toBeUndefined()
    expect(suggest(parseCondition(text)!, b, sickle, 4, { abilityUsed: false })?.answer).toBe(true)
    expect(suggest(parseCondition(text)!, b, sickle, 4, { abilityUsed: true })?.answer).toBe(false)
    const step = { instructions: [{ text: { en: 'Roar.' } }] }
    const roar = { code: 'aiInstruction', text: { en: 'Roar.' }, args: { instance: 'sickle-1' } }
    expect(abilityUsed([roar, { code: 'encounter' }], 'sickle-1', step)).toBe(false)
    expect(abilityUsed([{ code: 'encounter' }, roar], 'sickle-1', step)).toBe(true)
    expect(abilityUsed([{ code: 'encounter' }, roar], 'sickle-2', step)).toBe(false)
    expect(abilityUsed([], 'sickle-1', undefined)).toBeUndefined()
  })

  it('reads what lies on the figure, its card and the board', () => {
    const sickle = fig('sickle-1', 'combatant', 0, 0, { effects: ['burrowed'], tokens: { 'itlum-shard': 2 } })
    const rook = fig('adventurer:Rook', 'adventurer', 3, 0)
    const b = {
      ...board(sickle, rook),
      tokens: [
        { kind: 'miasma', at: { x: 3, y: 1 } },
        { kind: 'objective', at: { x: 3, y: 0 } },
      ],
    }
    const ask = (text: string) => suggest(parseCondition(text)!, b, sickle, 4)?.answer
    expect(ask('Is the Cave Sickle Burrowed?')).toBe(true)
    expect(ask('Is the Psionic Sickling Un-Burrowed?')).toBe(false)
    expect(ask('Is there an opponent within SOI and Alana is not Burrowed?')).toBe(false)
    expect(ask('Is this figure Latched onto an opponent?')).toBe(false)
    expect(ask('Does it have zero Itlum Shard tokens?')).toBe(false)
    expect(ask('It has 2 Itlum Shard tokens?')).toBe(true)
    expect(ask('Does it have an Itlum Shard token and an opponent within Range 3?')).toBe(true)
    expect(ask('Are there any Tentacle tokens on the board?')).toBe(false)
    expect(ask('Is there an unoccupied space with an Objective Token?')).toBe(false)
    expect(ask('Is an opponent and a Miasma token within SOI?')).toBe(true)
    expect(
      ask('Is there more than one opponent in or adjacent to a space containing a Miasma token, within SOI?'),
    ).toBe(false)
    expect(
      suggest(
        parseCondition('Is there an opponent in or adjacent to a space containing a Miasma token, within SOI?')!,
        b,
        sickle,
        4,
      ),
    ).toEqual({
      answer: true,
      reason: { key: 'opponentsNearToken', args: { token: 'miasma', list: 'adventurer:Rook (3)' } },
    })
  })

  it('answers from the positions and says why', () => {
    const sickle = fig('sickle-1', 'combatant', 0, 0)
    const rook = fig('adventurer:Rook', 'adventurer', 3, 2)
    const b = board(sickle, rook)
    expect(suggest(parseCondition('Is there an opponent adjacent?')!, b, sickle, 4)).toEqual({
      answer: false,
      reason: { key: 'nearest', args: { name: 'adventurer:Rook', n: 3 } },
    })
    expect(suggest(parseCondition('Is there an opponent within Range 4?')!, b, sickle, 4)?.answer).toBe(true)
    // 4 orthogonal steps bring it next to Rook (2,1 or 3,1…).
    expect(suggest(parseCondition('Can it Move and Attack an opponent?')!, b, sickle, 4)?.answer).toBe(true)
    expect(suggest(parseCondition('Can it Move and Attack an opponent?')!, b, sickle, 2)?.answer).toBe(false)
    const ally = { ...fig('sickle-2', 'combatant', 2, 0), damage: 2 }
    const withAlly = board(sickle, rook, ally)
    expect(suggest(parseCondition('Is another ally within SOI?')!, b, sickle, 4)?.answer).toBe(false)
    // Rook (3,2) is 3 squares from the ally (2,0): not adjacent; within 6 spaces of the sickle, but Rook is not adjacent
    expect(
      suggest(parseCondition('Is there an opponent adjacent and an ally within 6 spaces?')!, withAlly, sickle, 4)
        ?.answer,
    ).toBe(false)
    expect(suggest(parseCondition('Can Echo Move?')!, b, sickle, 4)?.answer).toBe(true)
    expect(suggest(parseCondition('Does it have 2 Damage or more?')!, withAlly, ally, 4)?.answer).toBe(true)
    expect(suggest(parseCondition('Is there another ally within SOI with Damage?')!, withAlly, sickle, 4)?.answer).toBe(
      true,
    )
  })
})

describe('instructions', () => {
  it('works out tokens, Types and whole groups', () => {
    const adlet = fig('adlet-1', 'combatant', 0, 0, { tags: ['TYPE:ADLET'] })
    const other = fig('adlet-2', 'combatant', 0, 2, { tags: ['TYPE:ADLET'] })
    const beast = fig('beast', 'combatant', 2, 2)
    const rook = fig('adventurer:Rook', 'adventurer', 1, 0)
    const echo = fig('adventurer:Echo', 'adventurer', 5, 5)
    const b: Board = {
      ...board(adlet, other, beast, rook, echo),
      tokens: [
        { kind: 'totem', at: { x: 8, y: 0 }, color: 'blue' },
        { kind: 'objective', at: { x: 0, y: 5 }, color: 'red' },
        { kind: 'itlum-deposit', at: { x: 3, y: 0 } },
        { kind: 'miasma', at: { x: 5, y: 4 } },
      ],
    }
    const plan = (text: string, acting = adlet) => planTurn([text], { board: b, acting, movement: 4 })[0]!
    expect(plan('All other Adlet Type allies within SOI remove an Itlum Shard token if able.')[0]).toMatchObject({
      kind: 'affect',
      candidates: [{ id: 'adlet-2' }],
    })
    expect(plan('All adjacent allies HEAL 4.', other)[0]).toMatchObject({ candidates: [] })
    expect(plan('All opponents within SOI are PULLED 4, FORCE 11.')[0]).toMatchObject({
      each: true,
      candidates: [{ id: 'adventurer:Rook' }],
    })
    expect(plan('PUSH 2, FORCE 13 all adjacent opponents.')[0]).toMatchObject({
      candidates: [{ id: 'adventurer:Rook' }],
    })
    expect(plan('The opponent within Range 4 of the most Adlet Type Combatants is dealt a TEAL die.')[0]).toMatchObject(
      {
        target: { id: 'adventurer:Rook' },
      },
    )
    expect(
      plan(
        'Remove all Miasma tokens within SOI. Opponents in or adjacent to a space that had a Miasma token that was removed are dealt…',
        beast,
      )[0],
    ).toMatchObject({ each: true, candidates: [{ id: 'adventurer:Echo' }] })
    expect(plan('MOVE towards the Red Objective token.')[0]).toMatchObject({ kind: 'move', to: { x: 0, y: 3 } })
    expect(
      plan('MOVE towards the nearest Totem. If no Totem is present, MOVE towards the Red Objective instead.'),
    ).toHaveLength(1)
    expect(plan('WARP to be adjacent to the nearest Itlum Deposit token within movement range.')[0]).toMatchObject({
      kind: 'move',
      to: { x: 2, y: 0 },
    })
    expect(parseInstruction('Burrow and MOVE towards the nearest ally.')).toHaveLength(1)
    expect(parseInstruction('THROW: PURPLE [die:purple] against the nearest opponent.')).toEqual([
      { kind: 'attack', spell: false, range: 4, target: { kind: 'nearest' } },
    ])
    expect(parseInstruction('LATCH onto the adjacent opponent with the lowest Total Armor Value.')).toEqual([
      {
        kind: 'attack',
        spell: false,
        range: 1,
        melee: true,
        target: { kind: 'criterion', text: 'with the lowest total armor value' },
      },
    ])
    expect(parseInstruction('MOVE towards Aisling.')).toEqual([
      { kind: 'move', rule: { kind: 'towards', who: 'ally', pick: 'nearest', name: 'aisling' } },
    ])
    expect(parseInstruction('Move up to 4 spaces farther from opponents.')).toEqual([
      { kind: 'move', rule: { kind: 'flee', n: 4 } },
    ])
    expect(parseInstruction('MOVE to be at up to REACH 2 from as many opponents as possible.')).toEqual([
      { kind: 'move', rule: { kind: 'putMost', who: 'opponent', n: 2 } },
    ])
    expect(plan('Move towards the opponent with the best Casting Die within movement range.', beast)[0]).toMatchObject({
      criterion: true,
    })
  })

  it('works out the abilities on its side, the adjacent opponents, SWAP and the moves by Type', () => {
    const adlet = fig('adlet-1', 'combatant', 0, 0, { tags: ['TYPE:ADLET'] })
    const hurt = fig('adlet-2', 'combatant', 2, 0, { tags: ['TYPE:ADLET'], damage: 3, effects: ['poison'] })
    const fine = fig('adlet-3', 'combatant', 0, 3, { tags: ['TYPE:ADLET'] })
    const rook = fig('adventurer:Rook', 'adventurer', 1, 0)
    const far = fig('adventurer:Far', 'adventurer', 5, 4)
    const b = board(adlet, hurt, fine, rook, far)
    const plan = (text: string, acting = adlet) => planTurn([text], { board: b, acting, movement: 4 })[0]!
    const heal = plan('Another ally within SOI with the most Damage HEALS 3.')[0]
    expect(heal).toMatchObject({ kind: 'affect', target: { id: 'adlet-2' } })
    expect(plan('Remove a Negative Effect from an ally in SOI.')[0]).toMatchObject({ target: { id: 'adlet-2' } })
    expect(plan('Another ally within SOI Gains Barrier.')[0]?.kind).toBe('affect')
    expect(plan('All adjacent opponents are PUSHED 2, FORCE 12.')[0]).toMatchObject({
      kind: 'affect',
      each: true,
      candidates: [{ id: 'adventurer:Rook' }],
    })
    expect(plan('SWAP places with the farthest ally within 6 spaces.')[0]).toMatchObject({
      kind: 'move',
      to: { x: 0, y: 3 },
    })
    // Rook, adjacent, blocks the lines from the corners: Far is out of sight, Rook is the farthest in sight
    expect(plan('SWAP places with the farthest opponent within Line of Sight.')[0]).toMatchObject({
      to: { x: 1, y: 0 },
    })
    const open = planTurn(['SWAP places with the farthest opponent within Line of Sight.'], {
      board: board(adlet, fig('adventurer:Near', 'adventurer', 3, 0), far),
      acting: adlet,
      movement: 4,
    })[0]![0]
    expect(open).toMatchObject({ to: { x: 5, y: 4 }, toward: 'adventurer:Far' })
    expect(parseInstruction('MOVE to put as many Damaged allies as possible within SOI.')).toEqual([
      { kind: 'move', rule: { kind: 'putMost', who: 'ally', n: 4, damaged: true } },
    ])
    expect(parseInstruction('Move 4 spaces to put as many Adlet Type Combatants within SOI.')).toEqual([
      { kind: 'move', rule: { kind: 'putMost', who: 'ally', n: 4, tag: 'TYPE:ADLET', spaces: 4 } },
    ])
    expect(parseInstruction('MOVE to be within Range 2 of as many Sickle allies as possible.')).toEqual([
      { kind: 'move', rule: { kind: 'putMost', who: 'ally', n: 2, tag: 'TYPE:SICKLE' } },
    ])
    expect(plan('MOVE to be within Range 2 of as many Adlet Type allies as possible.', far)).toBeDefined()
    expect(plan('MOVE towards an Adlet Type ally that is nearest to an opponent.', fine)[0]).toMatchObject({
      kind: 'move',
      toward: 'adlet-1',
    })
    expect(
      plan('MOVE 2 spaces towards the opponent within the SOI of the most Adlet Type Combatants.', fine)[0],
    ).toMatchObject({
      kind: 'move',
      toward: 'adventurer:Rook',
    })
  })

  it('splits an instruction into its Attacks and moves', () => {
    expect(
      parseInstruction('Make a [Melee] ATK. THEN: MOVE to be at up to Range 4 from an adjacent opponent.'),
    ).toEqual([
      { kind: 'attack', spell: false, range: 1, melee: true, target: { kind: 'any' } },
      { kind: 'move', rule: { kind: 'range', n: 4, upTo: true, pick: 'nearest', withinMovement: false } },
    ])
    expect(parseInstruction('Make a [Ranged] 4 ATK against the farthest opponent within Range.')).toEqual([
      { kind: 'attack', spell: false, range: 4, target: { kind: 'farthest' } },
    ])
    expect(parseInstruction('Make a [Melee] ATK against the opponent with the most Damage.')[0]).toMatchObject({
      target: { kind: 'criterion', text: 'with the most damage' },
    })
    expect(parseInstruction('If the Attack hit, move 4 spaces away from the target.')).toEqual([
      { kind: 'move', rule: { kind: 'away', n: 4 } },
    ])
    expect(parseInstruction('FU: Move the target up to 2 spaces towards the farthest ally.')).toEqual([])
    // "toward", as some homebrew cards write it
    expect(parseInstruction('MOVE toward the nearest opponent.')).toEqual(
      parseInstruction('MOVE towards the nearest opponent.'),
    )
  })

  it('moves towards the nearest opponent, then attacks from where it ends', () => {
    order = 0
    const sickle = fig('sickle-1', 'combatant', 0, 0)
    const rook = fig('adventurer:Rook', 'adventurer', 6, 0)
    const zeke = fig('adventurer:Zeke', 'adventurer', 0, 5)
    const [move, attack] = planTurn(['MOVE towards the nearest opponent.', 'Make a [Melee] ATK.'], {
      board: board(sickle, rook, zeke),
      acting: sickle,
      movement: 4,
    })
    expect(move).toEqual([
      { kind: 'move', from: { x: 0, y: 0 }, to: { x: 0, y: 4 }, cost: 4, toward: 'adventurer:Zeke', criterion: false },
    ])
    expect(attack?.[0]).toMatchObject({ kind: 'attack', target: { id: 'adventurer:Zeke', range: 1 } })
  })

  it('keeps its distance with "up to Range N", and stays when "within" already holds', () => {
    order = 0
    const animate = fig('animate-1', 'combatant', 3, 2)
    const rook = fig('adventurer:Rook', 'adventurer', 4, 2)
    const b = board(animate, rook)
    const upTo = planTurn(['MOVE to be at up to Range 4 from the nearest opponent.'], {
      board: b,
      acting: animate,
      movement: 6,
    })[0]?.[0]
    if (upTo?.kind !== 'move') throw new Error('a move was expected')
    expect(range(upTo.to, 1, rook.position, 1)).toBe(4)
    expect(parseInstruction('MOVE towards the ally nearest to an opponent.')).toEqual([
      { kind: 'move', rule: { kind: 'towards', who: 'ally', pick: 'nearOpponent' } },
    ])
    expect(parseInstruction('MOVE 4 spaces towards the most opponents.')).toEqual([
      { kind: 'move', rule: { kind: 'mostOpponents', n: 4 } },
    ])
    expect(
      parseInstruction('WARP to an unoccupied space within SOI to put as many opponents as possible within SOI.'),
    ).toEqual([{ kind: 'move', rule: { kind: 'warpMost' } }])
    expect(parseInstruction('Move to the furthest space possible from opponents.')).toEqual([
      { kind: 'move', rule: { kind: 'flee' } },
    ])
    expect(parseInstruction('MOVE to put the nearest opponent within SOI.')).toMatchObject([
      { kind: 'move', rule: { kind: 'range', n: 4, upTo: false } },
    ])
    expect(parseInstruction('MOVE to be at up to Range 3 from adjacent opponents.')).toMatchObject([
      { kind: 'move', rule: { kind: 'range', n: 3, upTo: true } },
    ])
    expect(parseInstruction('MOVE to be up to 3 spaces away from the nearest opponent.')).toEqual([
      { kind: 'move', rule: { kind: 'range', n: 3, upTo: true, pick: 'nearest', withinMovement: false } },
    ])
    const within = planTurn(['MOVE to be within Range 4 of the nearest opponent.'], {
      board: b,
      acting: animate,
      movement: 6,
    })[0]?.[0]
    expect(within).toEqual({ kind: 'stay', at: { x: 3, y: 2 } })
  })

  it('breaks ties with the Initiative Track', () => {
    order = 0
    const zeke = fig('adventurer:Zeke', 'adventurer', 1, 0)
    const rook = fig('adventurer:Rook', 'adventurer', 0, 1)
    const sickle = fig('sickle-1', 'combatant', 0, 0)
    const attack = planTurn(['Make a [Melee] ATK.'], {
      board: board(sickle, rook, zeke),
      acting: sickle,
      movement: 4,
    })[0]?.[0]
    expect(attack).toMatchObject({ target: { id: 'adventurer:Zeke' } })
  })
})

/** The same board with Terrain tokens on some squares. */
function withTerrain(b: Board, cells: Record<string, Terrain>): Board {
  return { ...b, terrain: new Map(Object.entries(cells)) }
}

describe('terrain', () => {
  it('knows a Terrain token by its catalogue type', () => {
    expect(terrainOf('um1:token/terrain/obstructing-long')).toBe('obstructing')
    expect(terrainOf('um1:token/terrain/obstructing-long-passage')).toBeUndefined()
    expect(terrainOf('um1:token/terrain/water-long-dark')).toBe('water')
    expect(terrainOf('um1:token/totem')).toBeUndefined()
  })

  it('goes around Obstructing and Dangerous Terrain, and pays 2 to leave Hindering Terrain', () => {
    const sickle = fig('sickle-1', 'combatant', 0, 0)
    const b = withTerrain(board(sickle), { '1,0': 'obstructing', '0,1': 'hindering', '2,1': 'dangerous' })
    const cost = new Map(reachable(b, sickle, 4).map((s) => [`${s.at.x},${s.at.y}`, s.cost]))
    expect(cost.has('1,0')).toBe(false)
    expect(cost.has('2,1')).toBe(false)
    expect(cost.get('0,1')).toBe(1)
    // Out of the Hindering square: 1 to get in, 2 to leave
    expect(cost.get('1,1')).toBe(3)
  })
})

describe('line of sight', () => {
  it('crosses the squares between the centres, offering both squares at a corner', () => {
    expect(lineCells({ x: 0, y: 0 }, { x: 3, y: 0 })).toEqual([[{ x: 1, y: 0 }], [{ x: 2, y: 0 }]])
    expect(lineCells({ x: 0, y: 0 }, { x: 2, y: 2 })).toEqual([
      [
        { x: 1, y: 0 },
        { x: 0, y: 1 },
      ],
      [{ x: 1, y: 1 }],
      [
        { x: 2, y: 1 },
        { x: 1, y: 2 },
      ],
    ])
  })

  it('stops at Obstructing Terrain, the edge of the tiles and opponents, not at allies', () => {
    const sickle = fig('sickle-1', 'combatant', 0, 2)
    const rook = fig('adventurer:Rook', 'adventurer', 4, 2)
    expect(sight(board(sickle, rook), sickle, rook)).toEqual({ clear: true, penalty: 0 })
    expect(sight(withTerrain(board(sickle, rook), { '2,2': 'obstructing' }), sickle, rook).clear).toBe(false)
    const blocker = fig('adventurer:Remi', 'adventurer', 2, 2)
    expect(sight(board(sickle, rook, blocker), sickle, rook).clear).toBe(false)
    // A Spell's SOI sees past figures
    expect(sight(board(sickle, rook, blocker), sickle, rook, true).clear).toBe(true)
    const ally = fig('sickle-2', 'combatant', 2, 2)
    expect(sight(board(sickle, rook, ally), sickle, rook)).toEqual({ clear: true, penalty: -1, ally: true })
    expect(sight(withTerrain(board(sickle, rook, ally), { '3,2': 'hindering' }), sickle, rook).penalty).toBe(-2)
    // Off the tiles: no Line of Sight
    const far = fig('adventurer:Zeke', 'adventurer', 0, 5)
    const holed = board(sickle, far)
    holed.squares.delete('0,4')
    expect(sight(holed, sickle, far).clear).toBe(false)
  })

  it('does not suggest a target hidden behind Obstructing Terrain', () => {
    const sickle = fig('sickle-1', 'combatant', 0, 2)
    const hidden = fig('adventurer:Rook', 'adventurer', 2, 2)
    const seen = fig('adventurer:Remi', 'adventurer', 0, 5)
    const b = withTerrain(board(sickle, hidden, seen), { '1,2': 'obstructing' })
    const [advice] = planTurn(['[Ranged] 4 ATK the nearest opponent.'], { board: b, acting: sickle })
    expect(advice?.[0]).toMatchObject({ kind: 'attack', target: { id: 'adventurer:Remi' } })
    const condition = parseCondition('Is there an opponent within Line of Sight?')!
    expect(suggest(condition, withTerrain(board(sickle, hidden), { '1,2': 'obstructing' }), sickle, 4)?.answer).toBe(
      false,
    )
    // Within Range also needs Line of Sight (rulebook p. 274)
    const range = parseCondition('Is there an opponent within Range 6?')!
    expect(suggest(range, withTerrain(board(sickle, hidden), { '1,2': 'obstructing' }), sickle, 4)).toEqual({
      answer: false,
      reason: { key: 'unseen', args: { list: 'adventurer:Rook (2)' } },
    })
  })
})

describe('printed terrain', () => {
  it('turns a square of the tile clockwise with the tile', () => {
    expect(rotate(1, 0, 0)).toEqual({ x: 1, y: 0 })
    expect(rotate(1, 0, 90)).toEqual({ x: 5, y: 1 })
    expect(rotate(1, 0, 180)).toEqual({ x: 4, y: 5 })
    expect(rotate(1, 0, 270)).toEqual({ x: 0, y: 4 })
  })

  it('reads the survey of a laid tile onto the board, special squares aside', () => {
    const rows = ['o.....', '.....s', '......', '......', '......', 'd....w']
    const terrain = printedTerrain({ x: 6, y: 0, rotation: 90, printed: rows })
    expect(Object.fromEntries(terrain)).toEqual({ '11,0': 'obstructing', '6,0': 'dangerous', '6,5': 'water' })
  })
})

describe('effects', () => {
  const loa = fig('loa-1', 'combatant', 0, 0)
  const rook = fig('adventurer:Rook', 'adventurer', 3, 0, { effects: ['darkness'] })
  const zeke = fig('adventurer:Zeke', 'adventurer', 1, 2)
  const ally = fig('earth-loa-1', 'combatant', 0, 2, { effects: ['barrier'] })

  it('reads the conditions about Effects within SOI', () => {
    expect(parseCondition('Is there a figure within SOI with an Effect?')).toEqual({
      kind: 'effectWithin',
      who: 'figure',
      has: true,
    })
    expect(parseCondition('Is there a figure with an Effect within SOI?')).toMatchObject({ kind: 'effectWithin' })
    expect(parseCondition('Is there another ally within SOI without Barrier?')).toEqual({
      kind: 'effectWithin',
      who: 'ally',
      effect: 'barrier',
      has: false,
    })
  })

  it('answers them from the Effects the GM reported', () => {
    const any = parseCondition('Is there a figure within SOI with an Effect?')!
    expect(suggest(any, board(loa, rook, zeke), loa, 4)?.answer).toBe(true)
    expect(suggest(any, board(loa, zeke), loa, 4)?.answer).toBe(false)
    const noBarrier = parseCondition('Is there another ally within SOI without Barrier?')!
    expect(suggest(noBarrier, board(loa, ally), loa, 4)?.answer).toBe(false)
    expect(suggest(noBarrier, board(loa, { ...ally, effects: [] }), loa, 4)?.answer).toBe(true)
  })

  it('aims first at the opponent with (or without) the Effect the card names', () => {
    const plan = (text: string) => planTurn([text], { board: board(loa, rook, zeke), acting: loa, movement: 0 })[0]?.[0]
    expect(plan('Make a [Ranged] 6 ATK, prioritizing an opponent with Darkness.')).toMatchObject({
      target: { id: 'adventurer:Rook' },
    })
    expect(
      plan('Cast a SPELL 6, prioritizing the opponent with the lowest Conviction Value without Darkness.'),
    ).toBeDefined()
    expect(plan('Cast a SPELL 6, prioritizing an opponent without Darkness. Inflict Darkness.')).toMatchObject({
      target: { id: 'adventurer:Zeke' },
    })
    // A second priority the board does not show stays with the GM
    expect(
      plan(
        'Make a [Ranged] 6 ATK, prioritizing an opponent with Darkness and a secondary priority of the most Damage.',
      ),
    ).toMatchObject({ target: undefined, candidates: [{ id: 'adventurer:Rook' }, { id: 'adventurer:Zeke' }] })
  })
})

/** The board with Elevation: `rows` of digits from the top-left square (the rest is at 1). */
function withElevation(b: Board, rows: string[]): Board {
  const elevation = new Map<string, number>()
  rows.forEach((row, y) => [...row].forEach((d, x) => elevation.set(`${x},${y}`, Number(d))))
  return { ...b, elevation }
}

describe('elevation', () => {
  it('reads the printed Elevation of a laid tile, turned with it', () => {
    const rows = ['311111', '111111', '111111', '111111', '111111', '111111']
    const levels = printedElevation({ x: 6, y: 0, rotation: 90, elevation: rows })
    expect(levels.get('11,0')).toBe(3)
    expect(levels.get('6,0')).toBe(1)
  })

  it('sees down from the edge of a height, with +1 to the Attack roll, but not from further back', () => {
    const edge = fig('sickle-1', 'combatant', 1, 0)
    const back = fig('sickle-2', 'combatant', 0, 0)
    const below = fig('adventurer:Rook', 'adventurer', 4, 0)
    // Squares 0 and 1 at 3, the rest at 1
    const b = withElevation(board(edge, below), ['33'])
    expect(sight(b, edge, below)).toEqual({ clear: true, penalty: 0, higher: true })
    expect(sight(b, below, edge)).toEqual({ clear: true, penalty: 0 })
    expect(sight(withElevation(board(back, below), ['33']), back, below).clear).toBe(false)
    // Same level: through lower squares, not over higher ones
    const left = fig('sickle-3', 'combatant', 0, 0)
    const right = fig('adventurer:Remi', 'adventurer', 4, 0)
    expect(sight(withElevation(board(left, right), ['22122']), left, right).clear).toBe(true)
    expect(sight(withElevation(board(left, right), ['11211']), left, right).clear).toBe(false)
    // A Spell's SOI ignores Elevation
    expect(sight(withElevation(board(left, right), ['11211']), left, right, true).clear).toBe(true)
  })

  it('ignores the figures below the higher level when looking down', () => {
    const edge = fig('sickle-1', 'combatant', 1, 0)
    const target = fig('adventurer:Rook', 'adventurer', 4, 0)
    const between = fig('adventurer:Remi', 'adventurer', 3, 0)
    expect(sight(withElevation(board(edge, target, between), ['33']), edge, target).clear).toBe(true)
    expect(sight(board(edge, target, between), edge, target).clear).toBe(false)
  })

  it('makes side by side figures Adjacent only with a change of 1 or less, and shortens Reach', () => {
    const sickle = fig('sickle-1', 'combatant', 0, 0)
    const rook = fig('adventurer:Rook', 'adventurer', 1, 0)
    const far = fig('adventurer:Remi', 'adventurer', 2, 0)
    expect(inReach(withElevation(board(sickle, rook), ['12']), sickle, rook, 1)).toBe(true)
    expect(inReach(withElevation(board(sickle, rook), ['13']), sickle, rook, 1)).toBe(false)
    expect(inReach(withElevation(board(sickle, rook), ['13']), sickle, rook, 2)).toBe(true)
    expect(inReach(withElevation(board(sickle, far), ['113']), sickle, far, 2)).toBe(false)
    const b = withElevation(board(sickle, rook), ['13'])
    const [melee] = planTurn(['Make a [Melee] ATK on the nearest opponent.'], { board: b, acting: sickle })
    expect(melee?.[0]).toMatchObject({ kind: 'attack', candidates: [] })
    const [ranged] = planTurn(['Make a [Ranged] 3 ATK on the nearest opponent.'], { board: b, acting: sickle })
    expect(ranged?.[0]).toMatchObject({ kind: 'attack', target: { id: 'adventurer:Rook' } })
    expect(suggest(parseCondition('Is there an opponent adjacent?')!, b, sickle, 0)?.answer).toBe(false)
  })

  it('climbs a change of 1, drops a change of 2, never more', () => {
    const sickle = fig('sickle-1', 'combatant', 1, 0)
    const reached = (rows: string[]) =>
      new Set(reachable(withElevation(board(sickle), rows), sickle, 1).map((s) => `${s.at.x},${s.at.y}`))
    expect(reached(['232'])).toEqual(new Set(['1,0', '0,0', '2,0', '1,1']))
    expect(reached(['141']).has('0,0')).toBe(false)
    expect(reached(['242']).has('0,0')).toBe(true)
    expect(reached(['141']).has('1,1')).toBe(false)
  })

  it('with FLIGHT, moves between any Elevation change', () => {
    const sickle = fig('sickle-1', 'combatant', 1, 0)
    const flying = reachable(withElevation(board(sickle), ['141']), sickle, 1, { flight: true }).map(
      (s) => `${s.at.x},${s.at.y}`,
    )
    expect(flying).toEqual(expect.arrayContaining(['0,0', '2,0', '1,1']))
  })
})

describe('LEAP and allies left out', () => {
  it('leaps in a straight line onto the most opponents', () => {
    const bear = fig('bear', 'combatant', 2, 2, { size: 2 })
    const a = fig('a', 'adventurer', 2, 0)
    const b = fig('b', 'adventurer', 5, 2)
    const c = fig('c', 'adventurer', 6, 3)
    const plan = planTurn(['LEAP 4 to be on the most opponents.'], {
      board: board(bear, a, b, c),
      acting: bear,
      movement: 4,
    })[0]!
    expect(plan[0]).toMatchObject({ kind: 'move', to: { x: 5, y: 2 }, cost: 3 })
  })

  it('leaves out the allies the card names', () => {
    expect(
      parseInstruction('MOVE to be within Range 2 of as many allies other than Cave Sickle Defenders as possible.'),
    ).toEqual([{ kind: 'move', rule: { kind: 'putMost', who: 'ally', n: 2, except: 'cave sickle defender' } }])
  })
})

describe('moves of other figures', () => {
  it('moves the other allies towards the named figure, and the nearest Drudge', () => {
    const boss = fig('boss', 'combatant', 0, 0, { card: 'The Pit Boss' })
    const imp = fig('imp', 'combatant', 8, 0, { card: 'Adlet Drudge' })
    const rook = fig('rook', 'adventurer', 8, 3)
    const b = board(boss, imp, rook)
    const plan = (text: string) => planTurn([text], { board: b, acting: boss, movement: 4 })[0]!
    expect(plan('All other allies move 4 spaces towards The Pit Boss.')).toMatchObject([
      { kind: 'move', mover: { id: 'imp' }, to: { x: 4 }, cost: 4 },
    ])
    expect(
      plan('The nearest Adlet Drudge moves up to 6 spaces to be adjacent to as many opponents as possible.')[0],
    ).toMatchObject({ mover: { id: 'imp' } })
  })
})

describe('WARP of another figure', () => {
  it('puts the Whimsie within SOI, close to the opponents, and Aisling next to Nightingale', () => {
    const bear = fig('bear', 'combatant', 0, 0, { card: 'Lure Bear' })
    const whimsie = fig('whimsie', 'combatant', 0, 5, { card: 'Whimsie' })
    const rook = fig('rook', 'adventurer', 10, 0)
    const b = board(bear, whimsie, rook)
    const plan = (text: string) => planTurn([text], { board: b, acting: bear, movement: 4 })[0]!
    expect(
      plan(
        'WARP the Whimsie to an unoccupied space within SOI of the Lure Bear, as close to as many opponents as possible.',
      ),
    ).toMatchObject([{ kind: 'move', mover: { id: 'whimsie' }, to: { x: 4, y: 0 } }])
    expect(plan('WARP Whimsie adjacent to Lure Bear.')).toMatchObject([
      { mover: { id: 'whimsie' }, to: { x: 0, y: 1 } },
    ])
  })
})

describe('Flank', () => {
  it('moves opposite an ally adjacent to the opponent', () => {
    const sickle = fig('sickle', 'combatant', 0, 2)
    const mate = fig('mate', 'combatant', 4, 2)
    const rook = fig('rook', 'adventurer', 3, 2)
    const plan = planTurn(['MOVE to Flank the nearest flankable opponent.'], {
      board: board(sickle, mate, rook),
      acting: sickle,
      movement: 4,
    })[0]!
    expect(plan[0]).toMatchObject({ kind: 'move', to: { x: 2, y: 2 }, toward: 'rook' })
  })
})

describe('coloured Objectives, Burrowed under an opponent, LEAP onto one', () => {
  it('reads them from the board', () => {
    const wurm = fig('wurm', 'combatant', 2, 2, { effects: ['burrowed'] })
    const rook = fig('rook', 'adventurer', 2, 2)
    const zeke = fig('zeke', 'adventurer', 6, 2)
    const b = { ...board(wurm, rook, zeke), tokens: [{ kind: 'objective', at: { x: 0, y: 0 }, color: 'red' }] }
    const ask = (text: string, acting = wurm) => suggest(parseCondition(text)!, b, acting, 4)?.answer
    expect(ask('Is the Red Objective token on the board?')).toBe(true)
    expect(ask('Is the Blue Objective token on the board?')).toBe(false)
    expect(ask('Is the Lich Wurm Burrowed and underneath an opponent?')).toBe(true)
    expect(ask('Is the Lich Wurm Burrowed and underneath an opponent?', { ...wurm, position: { x: 3, y: 3 } })).toBe(
      false,
    )
    expect(ask('Can the Lure Bear LEAP 4 to a space an opponent occupies?')).toBe(true)
    expect(ask('Can the Lure Bear LEAP 3 to a space an opponent occupies?')).toBe(false)
  })
})

describe('half its health and Flanking', () => {
  it('reads them from the board', () => {
    const ava = fig('ava', 'combatant', 2, 2, { damage: 5, health: 10 })
    const mate = fig('mate', 'combatant', 4, 2)
    const rook = fig('rook', 'adventurer', 3, 2)
    const b = board(ava, mate, rook)
    const ask = (text: string, acting = ava) =>
      suggest(parseCondition(text)!, b, acting, 4, { abilityUsed: false })?.answer
    expect(ask("It has Damage equal to half its health or more and this Ability hasn't been used?")).toBe(true)
    expect(
      ask("It has Damage equal to half its health or more and this Ability hasn't been used?", { ...ava, damage: 4 }),
    ).toBe(false)
    expect(ask('Is Ava Flanking an opponent?')).toBe(true)
    expect(ask('Is Ava Flanking an opponent?', { ...ava, position: { x: 0, y: 0 } })).toBe(false)
    expect(ask('Can Ezra Move and Flank an opponent?', { ...ava, position: { x: 0, y: 0 } })).toBe(true)
  })
})

describe('rangedTargets', () => {
  const enemy = (f: BoardFigure) => f.side === 'combatant'

  it('keeps the opponents within Range and in sight, nearest first', () => {
    const b = board(
      fig('adventurer:Remi', 'adventurer', 0, 0),
      fig('far', 'combatant', 5, 0),
      fig('near', 'combatant', 2, 2),
      fig('friend', 'adventurer', 1, 0),
    )
    expect(rangedTargets(b, 'adventurer:Remi', 4, enemy).map((t) => [t.id, t.range])).toEqual([['near', 2]])
  })

  it('leaves out an opponent behind Obstructing Terrain', () => {
    const b = withTerrain(board(fig('adventurer:Remi', 'adventurer', 0, 0), fig('hidden', 'combatant', 3, 0)), {
      '1,0': 'obstructing',
    })
    expect(rangedTargets(b, 'adventurer:Remi', 5, enemy)).toEqual([])
  })

  it('gives the penalty of a line through Hindering Terrain', () => {
    const b = withTerrain(board(fig('adventurer:Remi', 'adventurer', 0, 0), fig('veiled', 'combatant', 3, 0)), {
      '1,0': 'hindering',
    })
    expect(rangedTargets(b, 'adventurer:Remi', 5, enemy)[0]?.penalty).toBe(-1)
  })
})
