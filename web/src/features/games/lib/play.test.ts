import { describe, expect, it } from 'vitest'
import type { EncounterState } from '../api/types'
import { adventurerOf, healthLeft, paidThisTurn, playingNow, proposedAuthor, withAuthor } from './play'

const turn = (card: string, more: Partial<EncounterState> = {}) =>
  ({ round: 1, currentTurn: 0, initiativeTrack: [card], allies: [], ...more }) as unknown as EncounterState

describe('who did it', () => {
  it('is proposed from the turn, a second card included', () => {
    expect(playingNow(turn('adventurer:Rook#2'))).toEqual(['adventurer:Rook'])
    expect(playingNow(turn('hb:initiative/imp'))).toEqual([])
    expect(adventurerOf('imp-1')).toBeUndefined()
  })

  it('is the adventurer reacting while the turn waits, not an opponent reacting', () => {
    const reacting = (figure: string) => turn('adventurer:Rook', { reactions: [{ kind: 'counter', figure }] })
    expect(proposedAuthor(reacting('adventurer:Iris'))).toBe('adventurer:Iris')
    expect(proposedAuthor(reacting('ally:esper-1'))).toBe('ally:esper-1')
    expect(proposedAuthor(reacting('imp-1'))).toBe('adventurer:Rook')
    expect(proposedAuthor(turn('hb:initiative/imp'))).toBeNull()
  })

  it('goes on an opponent hurt, not on an adventurer hurt', () => {
    expect(withAuthor({ type: 'damage', instance: 'imp-1', amount: 2 }, 'adventurer:Rook')).toMatchObject({
      author: 'adventurer:Rook',
    })
    expect(
      withAuthor({ type: 'damage', instance: 'adventurer:Iris', amount: 2 }, 'adventurer:Rook'),
    ).not.toHaveProperty('author')
  })

  it('never replaces who was already said, nobody included', () => {
    const said = { type: 'defeat', instance: 'imp-1', author: null } as const
    expect(withAuthor(said, 'adventurer:Rook')).toEqual(said)
  })
})

describe('healthLeft', () => {
  it('shows what is left, the bar full when unhurt', () => {
    expect(healthLeft(0, 6)).toEqual({ text: '6 / 6', share: 100, tone: 'ok' })
    expect(healthLeft(3, 6)).toMatchObject({ text: '3 / 6', tone: 'low' })
    expect(healthLeft(8, 6)).toMatchObject({ text: '0 / 6', share: 0, tone: 'critical' })
    expect(healthLeft(2, undefined)).toMatchObject({ text: '−2' })
  })
})

describe('paidThisTurn', () => {
  const spent = (action: string, instance = 'adventurer:Rook') => ({ code: 'spent', args: { instance, action } })
  it('counts what the figure paid since its turn began, those given back left out', () => {
    const log = [
      spent('attack'),
      { code: 'turn', args: {} },
      spent('extraMove'),
      spent('extraMove'),
      spent('attack', 'adventurer:Nightingale'),
      { code: 'refunded', args: { instance: 'adventurer:Rook', action: 'extraMove' } },
      spent('move'),
    ]

    expect([...paidThisTurn(log, 'adventurer:Rook')]).toEqual([
      ['extraMove', 1],
      ['move', 1],
    ])
  })
})
