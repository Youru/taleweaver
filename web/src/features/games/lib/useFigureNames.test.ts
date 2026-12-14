import { describe, expect, it } from 'vitest'
import type { Combatant } from '@/features/catalog'
import { figureLabel, namedIn, nameFigures } from '@/shared/lib/figureNames'
import type { CombatantState } from '../api/types'
import { namesOf } from './useFigureNames'

const cards = new Map([
  ['hb:combatant/chief', { name: { en: 'Bandit Chief', fr: 'Chef bandit' } } as unknown as Combatant],
])
const chief = (instance: string, number: number) =>
  ({
    instance,
    number,
    card: 'hb:combatant/chief',
    family: 'bandit-chief',
    initiativeCards: ['hb:initiative/bandit-chief'],
  }) as CombatantState

describe('figure names', () => {
  it('names a combatant by its card and the number on its base, and its Initiative Card', () => {
    expect(namesOf({ combatants: [chief('bandit-chief-1', 4)] }, cards, 'fr')).toEqual([
      ['bandit-chief-1', 'Chef bandit 4'],
      ['bandit-chief', 'Chef bandit'],
    ])
  })

  it('never gives two figures the same name', () => {
    const names = namesOf({ combatants: [chief('bandit-chief-1', 1), chief('bandit-chief-2', 1)] }, cards, 'fr')
    expect(names.slice(0, 2).map(([, name]) => name)).toEqual(['Chef bandit 1', 'Chef bandit 2'])
  })

  it('replaces whole ids in a text, and only those it knows', () => {
    nameFigures([['bandit-1', 'Bandit 1']])
    expect(namedIn('bandit-1 (3), bandit-10 (4), peut-être')).toBe('Bandit 1 (3), bandit-10 (4), peut-être')
    expect(figureLabel('cave-sickle-2')).toBe('Cave sickle 2')
    expect(figureLabel('Rook')).toBe('Rook')
  })
})
