import { describe, expect, it } from 'vitest'
import type { ScenarioNode } from '@/features/scenarios'
import { atNight, roundsPlayed } from './contractTerms'

describe('roundsPlayed', () => {
  it('adds the highest round of each encounter', () => {
    const log = [
      { code: 'encounter' },
      { code: 'roundStart', args: { round: '1' } },
      { code: 'roundStart', args: { round: '3' } },
      { code: 'encounterEnd' },
      { code: 'encounter' },
      { code: 'roundStart', args: { round: '2' } },
    ]
    expect(roundsPlayed(log)).toBe(5)
  })
})

describe('atNight', () => {
  it('hides every tile but those of a starting zone', () => {
    const node = {
      id: 'road',
      type: 'encounter',
      tokens: {},
      endConditions: [],
      map: {
        tiles: [
          { ref: 'a', x: 0, y: 0 },
          { ref: 'b', x: 6, y: 0 },
          { ref: 'c', x: 0, y: 6, area: 'crypt' },
        ],
        tokens: [],
        zones: [{ id: 'start', kind: 'startingZone', rect: { x: 0, y: 1, w: 2, h: 4 } }],
        currents: [],
        elevation: [],
        areas: [{ id: 'crypt', revealedAtStart: false }],
      },
    } as unknown as ScenarioNode
    const dark = atNight(node, () => undefined)!
    expect(dark.map!.tiles.map((t) => t.area)).toEqual(['night-1', 'night-2', 'crypt'])
    expect(dark.map!.areas.map((a) => [a.id, a.revealedAtStart])).toEqual([
      ['crypt', false],
      ['night-1', true],
      ['night-2', false],
    ])
  })
})
