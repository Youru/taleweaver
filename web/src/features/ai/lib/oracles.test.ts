import { describe, expect, it } from 'vitest'
import { inReach, range, rangedTargets, reachable, sight, type Board, type BoardFigure, type Terrain } from './grid'
import { situationOf, type Weapon } from './situation'
import { SOI } from './conditions'
import { planTurn } from './instructions'

/**
 * Blind oracles: expected results written from the rules alone, without reading this code (cases MV-xx and
 * LOS-xx of the bench's blind-oracle file, kept outside this repository). The expectations are copied as
 * written: a failure is a gap to judge (the engine, or the oracle's reading), never a value to adjust here.
 * Generic figures only, no game text.
 */

const at = (s: string) => {
  const [x, y] = s.split(',').map(Number) as [number, number]
  return { x, y }
}

function board(
  figures: BoardFigure[],
  options: { terrain?: Record<string, Terrain>; elevation?: Record<string, number>; w?: number; h?: number } = {},
): Board {
  const squares = new Set<string>()
  for (let x = 0; x < (options.w ?? 12); x++) for (let y = 0; y < (options.h ?? 6); y++) squares.add(`${x},${y}`)
  return {
    squares,
    figures,
    terrain: new Map(Object.entries(options.terrain ?? {})),
    elevation: new Map(Object.entries(options.elevation ?? {})),
  }
}

let order = 0
const fig = (id: string, side: 'adv' | 'opp', pos: string, size = 1): BoardFigure => ({
  id,
  name: id,
  side,
  position: at(pos),
  size,
  damage: 0,
  initiative: order++,
})

const costTo = (b: Board, mover: BoardFigure, movement: number, target: string, flight = false) =>
  reachable(b, mover, movement, { flight }).find((r) => `${r.at.x},${r.at.y}` === target)?.cost

describe('blind oracles: movement', () => {
  it('MV-02 leaving Hindering costs 2', () => {
    const hero = fig('hero', 'adv', '0,0')
    const b = board([hero], { terrain: { '1,0': 'hindering' } })
    expect(costTo(b, hero, 3, '2,0')).toBe(3)
    expect(costTo(b, hero, 3, '3,0')).toBeUndefined()
  })

  it('MV-03 leaving an ally on Hindering costs 2, not more', () => {
    const hero = fig('hero', 'adv', '0,0')
    const ally = fig('ally', 'adv', '1,0')
    const b = board([hero, ally], { terrain: { '1,0': 'hindering' } })
    expect(costTo(b, hero, 4, '3,0')).toBe(4)
  })

  it('MV-04 never ends on an ally, never through an opponent', () => {
    const hero = fig('hero', 'adv', '0,1')
    const b = board([hero, fig('ally', 'adv', '1,1'), fig('foe', 'opp', '1,0')], { terrain: { '1,2': 'obstructing' } })
    expect(costTo(b, hero, 6, '1,1')).toBeUndefined()
    expect(costTo(b, hero, 6, '1,0')).toBeUndefined()
    expect(costTo(b, hero, 6, '2,1')).toBe(3)
  })

  it('MV-05 walking through Dangerous Terrain is not offered', () => {
    const hero = fig('hero', 'adv', '0,0')
    const b = board([hero], { terrain: { '1,0': 'dangerous' } })
    expect(costTo(b, hero, 4, '1,0')).toBeUndefined()
    // Only around it (4), never across it (2)
    expect(costTo(b, hero, 4, '2,0')).toBe(4)
  })

  it('MV-06 up 1 at most, down 2 at most', () => {
    const levels = { '0,0': 1, '1,0': 2, '2,0': 4, '3,0': 1, '4,0': 3 }
    const step = (from: string, to: string) => {
      const hero = fig('hero', 'adv', from)
      return costTo(board([hero], { elevation: levels, w: 5, h: 1 }), hero, 1, to) !== undefined
    }
    expect(step('0,0', '1,0')).toBe(true)
    expect(step('1,0', '0,0')).toBe(true)
    expect(step('1,0', '2,0')).toBe(false)
    expect(step('2,0', '1,0')).toBe(true)
    expect(step('2,0', '3,0')).toBe(false) // a drop of 3 defeats: never offered
    expect(step('3,0', '4,0')).toBe(false)
    expect(step('4,0', '3,0')).toBe(true)
  })

  it('MV-07 adjacent only with an Elevation change of 1 or less', () => {
    const hero = fig('hero', 'adv', '0,0')
    const foe1 = fig('foe1', 'opp', '1,0')
    const foe2 = fig('foe2', 'opp', '0,1')
    const b = board([hero, foe1, foe2], { elevation: { '1,0': 2, '0,1': 3 } })
    expect(inReach(b, hero, foe1, 1)).toBe(true)
    expect(inReach(b, hero, foe2, 1)).toBe(false)
  })

  it('MV-08 FLIGHT ignores Terrain, figures and Elevation, not walls', () => {
    const wisp = fig('wisp', 'opp', '0,0')
    const b = board([wisp, fig('hero', 'adv', '1,0'), fig('hero2', 'adv', '3,1')], {
      terrain: { '2,0': 'hindering', '3,0': 'dangerous', '0,1': 'obstructing' },
      elevation: { '4,0': 4 },
    })
    expect(costTo(b, wisp, 4, '4,0', true)).toBe(4)
    expect(costTo(b, wisp, 4, '1,0', true)).toBeUndefined()
    expect(costTo(b, wisp, 4, '0,1', true)).toBeUndefined()
  })

  it('MV-09 a 2x2 base pays for Terrain only when all of it is inside', () => {
    const ogre = fig('ogre', 'opp', '0,0', 2)
    const b = board([ogre], {
      terrain: { '3,0': 'obstructing', '3,2': 'obstructing', '2,0': 'hindering', '2,1': 'hindering' },
    })
    expect(costTo(b, ogre, 4, '1,0')).toBe(1)
    // From (1,0), half on Hindering, one step south costs 1: total 2
    expect(costTo(b, ogre, 4, '1,1')).toBe(2)
    // It never gets past the one-square corridor at (3,1)
    expect(reachable(b, ogre, 4).some((r) => r.at.x >= 2)).toBe(false)
  })

  it('MV-10 a 2x2 base across two Elevations moves if one square may', () => {
    const ogre = fig('ogre', 'opp', '0,0', 2)
    const b = board([ogre], {
      elevation: { '0,0': 4, '1,0': 4, '0,1': 4, '1,1': 4, '2,0': 1, '2,1': 3 },
    })
    expect(costTo(b, ogre, 1, '1,0')).toBe(1)
  })
})

describe('blind oracles: Line of Sight and range', () => {
  it('LOS-01 range counts diagonals', () => {
    expect(range(at('0,0'), 1, at('3,2'), 1)).toBe(3)
    expect(range(at('0,0'), 1, at('4,1'), 1)).toBe(4)
  })

  it('LOS-02 an opponent blocks, an ally gives -1', () => {
    const archer = fig('archer', 'adv', '0,0')
    const t1 = fig('t1', 'opp', '4,0')
    const t2 = fig('t2', 'opp', '2,4')
    const b = board([archer, fig('ally', 'adv', '2,0'), t1, fig('blocker', 'opp', '1,2'), t2])
    expect(sight(b, archer, t1)).toMatchObject({ clear: true, penalty: -1 })
    expect(sight(b, archer, t2).clear).toBe(false)
  })

  it('LOS-03 allies -1, Hindering -1, never more than -2', () => {
    const archer = fig('archer', 'adv', '0,0')
    const foe = fig('foe', 'opp', '5,0')
    const b = board([archer, fig('a1', 'adv', '1,0'), fig('a2', 'adv', '2,0'), foe], {
      terrain: { '3,0': 'hindering', '5,0': 'hindering' },
    })
    expect(sight(b, archer, foe)).toMatchObject({ clear: true, penalty: -2 })
  })

  // Gap: at a corner the engine picks the Hindering square (the blocked one aside); the oracle says a pure diagonal
  // touches only the diagonal squares. Rule to settle.
  it.fails('LOS-04 (interpretation) a pure diagonal crosses only the diagonal squares', () => {
    const archer = fig('archer', 'adv', '0,0')
    const foe = fig('foe', 'opp', '2,2')
    const b = board([archer, foe, fig('blocker', 'opp', '1,0')], { terrain: { '0,1': 'hindering' } })
    expect(sight(b, archer, foe)).toMatchObject({ clear: true, penalty: 0 })
  })

  // Gap from the oracle itself: centre to centre, the line runs through (1,0), the opponent's square.
  it.fails('LOS-04 variant (interpretation) through a corner, the free square is chosen', () => {
    const archer = fig('archer', 'adv', '0,0')
    const foe = fig('foe', 'opp', '2,1')
    const b = board([archer, foe, fig('blocker', 'opp', '1,0')], { terrain: { '0,1': 'hindering' } })
    expect(sight(b, archer, foe)).toMatchObject({ clear: true, penalty: 0 })
  })

  // Gap: the engine ignores figures below the higher level (the rule's sentence); the oracle follows example 1.
  it.fails('LOS-05 (interpretation) from higher up, only from the edge', () => {
    const levels = { '0,0': 3, '1,0': 3 }
    const n1 = fig('n1', 'adv', '1,0')
    const n2 = fig('n2', 'adv', '0,0')
    const foe = fig('foe', 'opp', '4,0')
    const b = board([n1, n2, foe], { elevation: levels })
    expect(sight(b, n1, foe)).toMatchObject({ clear: true, higher: true })
    expect(sight(b, n2, foe).clear).toBe(false)
    // An opponent on the same low level between them blocks (the rulebook's example 1)
    const withMid = board([n1, n2, foe, fig('mid', 'opp', '3,0')], { elevation: levels })
    expect(sight(withMid, n1, foe).clear).toBe(false)
  })

  it('LOS-06 on one level, over lower squares, never through higher ones', () => {
    const a = fig('a', 'adv', '0,0')
    const f1 = fig('f1', 'opp', '2,0')
    const bb = fig('b', 'adv', '0,2')
    const f2 = fig('f2', 'opp', '2,2')
    const b = board([a, f1, bb, f2], {
      elevation: { '0,0': 2, '1,0': 1, '2,0': 2, '0,2': 2, '1,2': 3, '2,2': 2 },
    })
    expect(sight(b, a, f1).clear).toBe(true)
    expect(sight(b, bb, f2).clear).toBe(false)
  })

  it('LOS-07 Spells: only walls block, SOI 4', () => {
    const caster = fig('caster', 'adv', '0,0')
    const foe = fig('foe', 'opp', '2,0')
    const t = fig('t', 'opp', '4,0')
    const t2 = fig('t2', 'opp', '0,5')
    const b = board([caster, foe, t, t2], { terrain: { '3,0': 'hindering' }, elevation: { '4,0': 3 } })
    expect(SOI).toBe(4)
    expect(sight(b, caster, foe, true)).toMatchObject({ clear: true, penalty: 0 })
    expect(sight(b, caster, t, true)).toMatchObject({ clear: true, penalty: 0 })
    expect(range(caster.position, 1, t2.position, 1)).toBeGreaterThan(SOI)
  })

  it('LOS-09 (interpretation) REACH and Elevation', () => {
    const lancer = fig('lancer', 'adv', '0,0')
    const f1 = fig('f1', 'opp', '2,0')
    const f2 = fig('f2', 'opp', '2,1')
    const f3 = fig('f3', 'opp', '0,1')
    const b = board([lancer, f1, f2, f3], { elevation: { '2,0': 2, '2,1': 3, '0,1': 3 } })
    expect(inReach(b, lancer, f1, 2)).toBe(true)
    expect(inReach(b, lancer, f2, 2)).toBe(false)
    expect(inReach(b, lancer, f3, 2)).toBe(true)
  })

  it('LOS-10 a Ranged Attack on an adjacent figure is allowed, without flanking', () => {
    const archer = fig('archer', 'adv', '1,0')
    const foe = fig('foe', 'opp', '1,1')
    const brawler = fig('brawler', 'adv', '1,2')
    const b = board([archer, foe, brawler])
    const weapons: Record<string, Weapon> = { archer: { melee: false, reach: 0 }, brawler: { melee: true, reach: 1 } }
    const weaponOf = (id: string) => weapons[id]
    expect(rangedTargets(b, 'archer', 4, (f) => f.side === 'opp').map((t) => t.id)).toContain('foe')
    expect(situationOf(b, 'archer', 'foe', weaponOf)?.flank).toBe(false)
    expect(situationOf(b, 'brawler', 'foe', weaponOf)?.flank).toBe(false)
  })

  // Gap from the oracle itself: every line from (0,1) to the 2x2 base crosses the wall at (2,1).
  it.fails('LOS-12 a large base: any of its squares will do', () => {
    const ogre = fig('ogre', 'opp', '4,0', 2)
    const archer = fig('archer', 'adv', '0,1')
    const b = board([ogre, archer], { terrain: { '2,1': 'obstructing' } })
    expect(range(archer.position, 1, ogre.position, 2)).toBeLessThanOrEqual(4)
    expect(sight(b, archer, ogre).clear).toBe(true)
    expect(sight(b, ogre, archer).clear).toBe(true)
  })
})

describe('blind oracles: AI', () => {
  const plan = (texts: string[], b: Board, acting: BoardFigure, movement?: number) =>
    planTurn(texts, { board: b, acting, ...(movement !== undefined && { movement }) })

  it('AI-03 "the most damaged" is chosen among the possible targets only', () => {
    const brute = fig('brute', 'opp', '2,2')
    const a = { ...fig('a', 'adv', '3,2'), damage: 2 }
    const b = { ...fig('b', 'adv', '6,2'), damage: 9 }
    const [attack] = plan(
      ['Make a [Melee] ATK against the opponent with the most Damage.'],
      board([brute, a, b]),
      brute,
    )
    const first = attack?.[0]
    if (first?.kind !== 'attack') throw new Error('an attack was expected')
    expect(first.candidates.map((c) => c.id)).toEqual(['a'])
  })

  it('AI-06 a Melee ATK with nobody adjacent has no target', () => {
    const brute = fig('brute', 'opp', '2,2')
    const [attack] = plan(['Make a [Melee] ATK.'], board([brute, fig('hero', 'adv', '5,2')]), brute)
    const first = attack?.[0]
    expect(first?.kind === 'attack' ? first.candidates : []).toEqual([])
  })

  it('AI-08 "away" goes as far as it can, here 1 square', () => {
    const animate = fig('animate', 'opp', '2,2')
    const hero = fig('hero', 'adv', '1,2')
    const walls = Object.fromEntries(['4,2', '3,1', '3,3', '2,1', '2,3'].map((c) => [c, 'obstructing' as Terrain]))
    const [, move] = plan(
      ['Make a [Melee] ATK.', 'MOVE 2 spaces away from the target.'],
      board([animate, hero], { terrain: walls }),
      animate,
      6,
    )
    expect(move?.[0]).toMatchObject({ kind: 'move', to: { x: 3, y: 2 }, cost: 1 })
  })

  it('AI-09 "within" does not move when already there', () => {
    const caster = fig('caster', 'opp', '0,0')
    const near = plan(
      ['MOVE to be within Range 4 of the nearest opponent.'],
      board([caster, fig('hero', 'adv', '3,0')]),
      caster,
      6,
    )
    expect(near[0]?.[0]?.kind).toBe('stay')
    const far = plan(
      ['MOVE to be within Range 4 of the nearest opponent.'],
      board([caster, fig('hero', 'adv', '7,0')]),
      caster,
      6,
    )
    expect(far[0]?.[0]).toMatchObject({ kind: 'move', to: { x: 3, y: 0 } })
  })

  it('AI-11 never defeats itself to come closer', () => {
    const brute = fig('brute', 'opp', '0,0')
    const danger = Object.fromEntries(['1,0', '2,0', '0,1', '1,1'].map((c) => [c, 'dangerous' as Terrain]))
    const [move] = plan(
      ['MOVE towards the nearest opponent.'],
      board([brute, fig('hero', 'adv', '4,0')], { terrain: danger }),
      brute,
      2,
    )
    const first = move?.[0]
    expect(first === undefined || first.kind === 'stay').toBe(true)
  })

  it('AI-13 "towards" a figure ends on the nearest adjacent square, corners included', () => {
    const brute = fig('brute', 'opp', '0,0')
    const [move] = plan(['MOVE towards the nearest opponent.'], board([brute, fig('hero', 'adv', '3,3')]), brute, 6)
    expect(move?.[0]).toMatchObject({ kind: 'move', to: { x: 2, y: 2 }, cost: 4 })
  })

  it('AI-14 "nearest" is counted in movement, never through a wall', () => {
    const brute = fig('brute', 'opp', '2,2')
    const wall = Object.fromEntries(
      ['0,1', '1,1', '2,1', '3,1', '4,1', '5,1'].map((c) => [c, 'obstructing' as Terrain]),
    )
    const [move] = plan(
      ['MOVE towards the nearest opponent.'],
      board([brute, fig('a', 'adv', '2,0'), fig('b', 'adv', '6,2')], { terrain: wall }),
      brute,
      6,
    )
    expect(move?.[0]).toMatchObject({ kind: 'move', toward: 'b' })
  })
})
