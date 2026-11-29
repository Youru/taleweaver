import { describe, expect, it } from 'vitest'
import type { DraftAction, DraftNode } from '../api/types'
import { exitsOf, newScene, setExit } from './graph'
import { printBlocks } from './printChecks'

const show = (en: string): DraftAction => ({ do: 'showText', text: { en } })
const go = (node: string): DraftAction => ({ do: 'goToNode', node })
const ifFlag = (flag: string, then: DraftAction[], otherwise: DraftAction[]): DraftAction => ({
  do: 'branch',
  if: [{ var: flag, op: '==', value: true }],
  then,
  else: otherwise,
})

// A new flag, then two checks: the second one is the NO of the first
const mechanics: DraftAction[] = [
  show('New Story Flag: Mark the Story Flag Book on the Adventure Sheet.'),
  { do: 'setFlag', flag: 'book' },
  show('Flag Check: Does the party have the Story Flag Rested?'),
  ifFlag('rested', [go('a')], [show('Flag Check: Does the party have the Story Flag Guide?'), ifFlag('guide', [go('b')], [go('c')])]),
]
const scene: DraftNode = { ...newScene('girl', 'en', 'A girl'), mechanics }

describe('flag checks', () => {
  it('are exits of the scene, YES then NO, nested ones included', () => {
    expect(exitsOf(scene).map((e) => [e.key, e.kind, e.label?.en, e.target])).toEqual([
      ['goto:0', 'check', 'Yes', 'a'],
      ['goto:1', 'check', 'No › Yes', 'b'],
      ['goto:2', 'check', 'No › No', 'c'],
    ])
  })

  it('lead elsewhere when their exit is changed', () => {
    const changed = setExit(scene, 'goto:2', 'd')
    expect(exitsOf(changed).map((e) => e.target)).toEqual(['a', 'b', 'd'])
  })

  it('print as the books do: the notice, the check, then the check its NO continues to', () => {
    const blocks = printBlocks(mechanics, 'en', () => undefined, (id) => `Continue to ${id}`)
    expect(blocks).toEqual([
      { kind: 'text', title: 'New Story Flag:', body: 'Mark the Story Flag Book on the Adventure Sheet.' },
      {
        kind: 'check',
        title: 'Flag Check:',
        body: 'Does the party have the Story Flag Rested?',
        yes: { lines: [], to: 'Continue to a' },
        no: { lines: [], below: true },
      },
      {
        kind: 'check',
        title: 'Flag Check:',
        body: 'Does the party have the Story Flag Guide?',
        yes: { lines: [], to: 'Continue to b' },
        no: { lines: [], to: 'Continue to c' },
      },
    ])
  })
})

describe('a remembered answer tested value by value', () => {
  const is = (value: string, then: DraftAction[], otherwise: DraftAction[]): DraftAction => ({
    do: 'branch',
    if: [{ var: 'who', op: '==', value }],
    then,
    else: otherwise,
  })
  it('prints as a list of values, not as nested YES and NO', () => {
    const actions = [show('Depending on who was taken, continue.'), is('A', [go('a')], [is('B', [go('b')], [is('C', [go('c')], [])])])]
    expect(printBlocks(actions, 'en', () => undefined, (id) => `Continue to ${id}`)).toEqual([
      {
        kind: 'cases',
        body: 'Depending on who was taken, continue.',
        cases: [
          { label: 'A', outcome: { lines: [], to: 'Continue to a' } },
          { label: 'B', outcome: { lines: [], to: 'Continue to b' } },
          { label: 'C', outcome: { lines: [], to: 'Continue to c' } },
        ],
      },
    ])
  })
  it('prints thresholds of a score as a list, each headed by its text lead', () => {
    const atLeast = (value: number, then: DraftAction[], otherwise: DraftAction[]): DraftAction => ({
      do: 'branch',
      if: [{ var: 'grade', op: '>=', value }],
      then,
      else: otherwise,
    })
    const actions = [
      show('Determine your grade.'),
      atLeast(60, [show('60+: Gain 240 Gold.'), { do: 'gainGold', amount: 240 }], [atLeast(47, [show('47-59: Gain 280 Gold.')], [show('46 or less: Gain 300 Gold.')])]),
    ]
    expect(printBlocks(actions, 'en', (a) => a.do, (id) => id)).toEqual([
      {
        kind: 'cases',
        body: 'Determine your grade.',
        cases: [
          { label: '60+', outcome: { lines: ['Gain 240 Gold.'] } },
          { label: '47-59', outcome: { lines: ['Gain 280 Gold.'] } },
          { label: '46 or less', outcome: { lines: ['Gain 300 Gold.'] } },
        ],
      },
    ])
  })
  it('drop what the box already says: the answer head and a lone "continue to"', () => {
    const check: DraftAction = {
      do: 'askSkillCheck',
      options: [{ skill: 'presence', difficulty: 12 }],
      pass: [show('PASS: Gain 1 XP.'), go('a')],
      fail: [show('FAIL: Continue to Elsewhere.'), go('b')],
    }
    const [block] = printBlocks([check], 'en', () => 'Presence 12', (id) => `Continue to ${id}, p. 4`)
    expect(block).toMatchObject({
      kind: 'check',
      skill: true,
      yes: { lines: ['Gain 1 XP.'], to: 'Continue to a, p. 4' },
      no: { lines: [], to: 'Continue to b, p. 4' },
    })
  })
})
