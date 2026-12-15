import { describe, expect, it } from 'vitest'
import type { Combatant } from '@/features/catalog'
import {
  contentLabel,
  familyName,
  figureLabel,
  nameFigures,
  namedIn,
  tokenLabel,
  tokenName,
} from '@/shared/lib/figureNames'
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

describe('content names', () => {
  const words: Record<string, string> = { 'workshop.map.color.blue': 'bleu', 'workshop.map.colorOf.exit.blue': 'bleue' }
  const translate = (key: string, args: Record<string, string>) => words[key] ?? `${args.name} ${args.color}`
  const has = (key: string) => key in words

  it('reads a token by its name and its colour, spelled out when nobody named it', () => {
    nameFigures([[tokenName('hb:token/exit'), 'Sortie']])

    expect(tokenLabel('exit:blue', translate, has)).toBe('Sortie bleue')
    expect(tokenLabel('exit', translate, has)).toBe('Sortie')
    expect(tokenLabel('big-totem:blue', translate, has)).toBe('Big totem bleu')
  })

  it('reads a content id by its name, and leaves what is not an id', () => {
    nameFigures([['hb:item/iron-blade', 'Lame de fer']])

    expect(contentLabel('hb:item/iron-blade')).toBe('Lame de fer')
    expect(contentLabel('hb:item/old-shield')).toBe('Old shield')
    expect(contentLabel('Anatomy II')).toBe('Anatomy II')
  })
})

it('keeps the name of a figure when its family has another', () => {
  nameFigures([['wolf', 'Loup gris']])
  nameFigures([
    [familyName('wolf'), 'Loup'],
    [familyName('bear'), 'Ours'],
  ])

  expect(contentLabel('wolf')).toBe('Loup gris')
  expect(contentLabel('bear')).toBe('Ours')
})
