import { describe, expect, it } from 'vitest'
import { diceText } from './diceText'

describe('dice in a text', () => {
  it('are the colours printed in capitals', () => {
    expect(diceText('Roll the BLACK die. Deal a VIOLET.')).toEqual([
      { text: 'Roll the ' },
      { text: 'BLACK', die: 'black' },
      { text: ' die. Deal a ' },
      { text: 'VIOLET', die: 'purple' },
      { text: '.' },
    ])
  })
  it('leave out token colours and plain words', () => {
    expect(diceText('Discard the OBJECTIF BLEU and the BLUE LOOT, then Red.')).toEqual([
      { text: 'Discard the OBJECTIF BLEU and the BLUE LOOT, then Red.' },
    ])
  })
  it('keep two dice side by side', () => {
    expect(diceText('a RED GREEN Conviction').filter((p) => 'die' in p).map((p) => p.text)).toEqual(['RED', 'GREEN'])
  })
})

describe('dice of The Pit Boss', () => {
  it('reads FIRE and SKY before "die", not in a title', () => {
    expect(diceText('Deal a FIRE die of MAGIC DMG.').filter((p) => 'die' in p)).toEqual([{ text: 'FIRE', die: 'fire' }])
    expect(diceText('WHY ARE THEY ON FIRE?').some((p) => 'die' in p)).toBe(false)
    expect(diceText('2 SKY dice').filter((p) => 'die' in p)).toEqual([{ text: 'SKY', die: 'sky' }])
  })
})
