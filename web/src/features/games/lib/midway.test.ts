import { describe, expect, it } from 'vitest'
import type { ScenarioNode } from '@/features/scenarios'
import { cardsBefore, hiddenCardsByChapter, itemIds, sheetFile, stepName, stepsByChapter, stepsOnPage, unspentXp } from './midway'

const node = (id: string, extra: Partial<ScenarioNode> = {}): ScenarioNode =>
  ({ id, type: 'scene', tokens: {}, endConditions: [], ...extra }) as ScenarioNode

describe('midway', () => {
  const nodes = [
    node('a', { page: 12, chapter: 'c1', title: { fr: 'Arrivée', en: 'Arrival' } }),
    node('b', { page: 12, chapter: 'c1', type: 'encounter', name: { en: 'Fight' } }),
    node('c', { page: 30, chapter: 'c2' }),
    node('loose'),
  ]

  it('lists every step printed on a page', () => {
    expect(stepsOnPage(nodes, 12).map((n) => n.id)).toEqual(['a', 'b'])
    expect(stepsOnPage(nodes, 99)).toEqual([])
    expect(stepsOnPage(nodes, null)).toEqual([])
  })

  it('names a step by its title, else an encounter by its name, else by its id', () => {
    expect(stepName(nodes[0]!, 'fr')).toBe('Arrivée')
    expect(stepName(nodes[1]!, 'fr')).toBe('Fight')
    expect(stepName(nodes[3]!, 'en')).toBe('loose')
  })

  it('groups the steps by chapter, those of none last', () => {
    const groups = stepsByChapter({ nodes, chapters: [{ id: 'c1' }, { id: 'c2' }, { id: 'empty' }] })
    expect(groups.map((g) => [g.id, g.steps.map((n) => n.id)])).toEqual([
      ['c1', ['a', 'b']],
      ['c2', ['c']],
      ['', ['loose']],
    ])
  })

  it('takes the sheet out of a save or an export, and nothing out of another file', () => {
    const campaign = { gold: 3 }
    expect(sheetFile(JSON.stringify({ scenario: 's', commands: [1], state: { campaign, log: [] } }))).toEqual({
      scenario: 's',
      campaign,
    })
    expect(sheetFile(JSON.stringify({ format: 'taleweaver.actExport', scenario: 's', campaign }))).toEqual({
      scenario: 's',
      campaign,
    })
    expect(sheetFile('{"scenario":"s"}')).toBeNull()
    expect(sheetFile('null')).toBeNull()
    expect(sheetFile('not json')).toBeNull()
  })

  it('reads the XP left once the Disciplines are paid', () => {
    expect(unspentXp({ name: 'X', xp: 5, disciplines: [{ id: 'spark', xp: 3 }] })).toBe(2)
  })

  it('keeps the catalogue ids of the cards, not those still to draw', () => {
    expect(
      itemIds([
        { id: 'item-1', item: 'sword', flipped: false },
        { id: 'item-2', flipped: false },
      ]),
    ).toEqual(['sword'])
  })

  it('lists the Hidden Cards by chapter and suggests those before the entry', () => {
    const reveal = (code: string) => ({ do: 'revealHiddenCard', size: 'small', code })
    const steps = [
      node('x', {
        chapter: 'c1',
        gmNote: undefined,
        ...({ onEnter: [reveal('UM2'), { if: {}, then: [reveal('UM1')] }] } as object),
      }),
      node('y', { chapter: 'c2', ...({ onEnter: [reveal('UM2'), reveal('UM9')] } as object) }),
      node('z', { chapter: 'c3' }),
    ]
    const groups = hiddenCardsByChapter({ nodes: steps, chapters: [{ id: 'c1' }, { id: 'c2' }, { id: 'c3' }] })
    expect(groups.map((g) => g.cards)).toEqual([['small:UM1', 'small:UM2'], ['small:UM9'], []])
    expect(cardsBefore(groups, 'c3')).toEqual(['small:UM1', 'small:UM2', 'small:UM9'])
    expect(cardsBefore(groups, 'c1')).toEqual([])
    expect(cardsBefore(groups, undefined)).toEqual([])
  })
})
