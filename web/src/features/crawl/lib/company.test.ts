import { describe, expect, it } from 'vitest'
import { epicRecap, insignia, randomCompanyName, startRanks, totalXp } from './company'

describe('company', () => {
  it('proposes a name from the lists', () => {
    expect(randomCompanyName(() => 0)).toBe('The Iron Lanterns')
    expect(randomCompanyName(() => 0.99)).toBe('The Stubborn Thorns')
  })

  it('starts an Epic run at Rank 1 only', () => {
    expect(startRanks('epic', [1, 2, 3])).toEqual([1])
    expect(startRanks('ordered', [1, 2, 3])).toEqual([1, 2, 3])
    expect(startRanks('free', [])).toEqual([1])
  })

  it('draws one chevron per Rank, up to 7', () => {
    expect(insignia(1)).toBe('▲')
    expect(insignia(3)).toBe('▲▲▲')
    expect(insignia(9)).toHaveLength(7)
  })

  it('adds up the party XP', () => {
    expect(totalXp([{ xp: 3 }, { xp: 5 }])).toBe(8)
    expect(totalXp(null)).toBe(0)
  })

  it('sums up an Epic run', () => {
    const recap = epicRecap({
      chronicle: [
        { rank: 1, outcome: 'success', goldGained: 30, xpGained: 4 },
        { rank: 2, outcome: 'gameOver', goldGained: 0, xpGained: 0 },
      ],
      party: { party: [{ name: 'Mira', xp: 5 }] },
    })
    expect(recap).toMatchObject({ won: false, ranksWon: [1], lastRank: 2, successes: 1, failures: 1, gold: 30, xp: 4 })
    expect(recap.adventurers).toEqual([{ name: 'Mira', xp: 5 }])
  })
})
