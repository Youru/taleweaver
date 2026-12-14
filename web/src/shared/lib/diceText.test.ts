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
    expect(
      diceText('a RED GREEN Conviction')
        .filter((p) => 'die' in p)
        .map((p) => p.text),
    ).toEqual(['RED', 'GREEN'])
  })
})

describe('icons printed in a text', () => {
  it('are read from their tags, with their number', () => {
    expect(diceText('[star] +2, then [book 4].')).toEqual([
      { text: '', icon: 'star' },
      { text: ' +2, then ' },
      { text: '4', icon: 'book' },
      { text: '.' },
    ])
    expect(diceText('a [Melee] or [Melee or Ranged] ATK').flatMap((p) => ('icon' in p ? [p.icon] : []))).toEqual([
      'melee',
      'meleeRanged',
    ])
  })
  it('do not double the icon of a die already named', () => {
    const dice = (text: string) => diceText(text).flatMap((p) => ('die' in p ? [p.die] : []))
    expect(dice('THROW: PURPLE [die:purple] at them')).toEqual(['purple'])
    expect(dice('[die:white] [die:black] [defense].')).toEqual(['white', 'black'])
    expect(dice('[die:red] [die:red]')).toEqual(['red', 'red'])
  })
  it('leave what is no icon as written', () => {
    expect(diceText('taken [sic] as is')).toEqual([{ text: 'taken [sic] as is' }])
  })
})

describe('dice of The Pit Boss', () => {
  it('reads FIRE and SKY before "die", not in a title', () => {
    expect(diceText('Deal a FIRE die of MAGIC DMG.').filter((p) => 'die' in p)).toEqual([{ text: 'FIRE', die: 'fire' }])
    expect(diceText('WHY ARE THEY ON FIRE?').some((p) => 'die' in p)).toBe(false)
    expect(diceText('2 SKY dice').filter((p) => 'die' in p)).toEqual([{ text: 'SKY', die: 'sky' }])
  })
})
