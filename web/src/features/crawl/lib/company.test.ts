import { describe, expect, it } from 'vitest'
import { insignia, randomCompanyName, startRanks, totalXp } from './company'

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
})
