import { describe, expect, it } from 'vitest'
import type { SymbolAbility } from './abilities'
import { resolveAttack, type AttackRoll, type AttackSetup } from './attack'
import { effectMods } from './effects'
import { resolveSpell } from './spell'

/**
 * Blind oracles (cases ATK-xx, AI-16, EFF-09 of the bench's blind-oracle file, kept outside this repository):
 * expectations written from the rules alone, copied as written. A failure is a gap to judge, not a value to adjust.
 */

const boost = (cost: Partial<SymbolAbility['cost']>, amount: number): SymbolAbility => ({
  cost: { shield: 0, book: 0, star: 0, ...cost },
  boost: { kind: 'physical', amount },
  text: `+${amount}`,
})

const setup = (o: Partial<AttackSetup> = {}): AttackSetup => ({
  pool: ['white', 'purple'],
  empower: false,
  toHit: 0,
  physical: 0,
  pierce: 0,
  abilities: [],
  defense: 9,
  armor: 0,
  dodge: false,
  ...o,
})

const roll = (o: Partial<AttackRoll> = {}): AttackRoll => ({
  total: 0,
  shield: 0,
  book: 0,
  star: 0,
  skull: false,
  dodgeShields: 0,
  dodgeSkull: false,
  ...o,
})

describe('blind oracles: Attacks', () => {
  it('ATK-01 a whole Attack: difference, symbols, Armor Piercing', () => {
    const out = resolveAttack(
      setup({ defense: 9, armor: 2, pierce: 2, abilities: [boost({ shield: 2 }, 2), boost({ star: 1 }, 1)] }),
      roll({ total: 13, shield: 3, star: 1, book: 2 }),
    )
    expect(out).toMatchObject({ hit: true, difference: 4, final: 7 })
  })

  it('ATK-02 a roll equal to Defense hits with a difference of 0', () => {
    const out = resolveAttack(setup({ defense: 9, armor: 1 }), roll({ total: 9 }))
    expect(out).toMatchObject({ hit: true, difference: 0, final: 0 })
  })

  it('ATK-03 the skull on the Empower die misses', () => {
    const out = resolveAttack(setup({ defense: 8, empower: true }), roll({ total: 15, skull: true }))
    expect(out.hit).toBe(false)
  })

  it('ATK-04 DODGE: +1 Defense per shield, nothing on the skull, never under Darkness', () => {
    expect(resolveAttack(setup({ defense: 7, dodge: true }), roll({ total: 8, dodgeShields: 2 })).hit).toBe(false)
    expect(
      resolveAttack(setup({ defense: 7, dodge: true }), roll({ total: 8, dodgeShields: 2, dodgeSkull: true })).hit,
    ).toBe(true)
    expect(effectMods([], ['darkness']).noDodge).toBe(true)
  })

  it('AI-16 symbols are spent for the most Damage', () => {
    const out = resolveAttack(
      setup({ defense: 7, armor: 0, abilities: [boost({ shield: 1 }, 1), boost({ shield: 2 }, 3)] }),
      roll({ total: 9, shield: 3 }),
    )
    expect(out).toMatchObject({ hit: true, difference: 2, final: 6 })
  })

  it('EFF-09 (interpretation) Wilt: +2 IRREDUCIBLE on a hit', () => {
    const mods = effectMods([], ['wilt'])
    // 3 PHYSICAL before Armor 2: a hit with a difference of 3
    const out = resolveAttack(setup({ defense: 6, armor: 2, irreducible: mods.irreducible }), roll({ total: 9 }))
    expect(out.final).toBe(3)
  })

  it('ATK-11 Spell: Force = X + casting die; an equal Conviction resists', () => {
    const spell = { casting: 'purple', force: 6, empower: false, conviction: ['purple', 'purple'] }
    expect(resolveSpell(spell, { casting: 3, books: 0, skull: false, conviction: 9 })).toMatchObject({
      force: 9,
      resisted: true,
    })
    expect(resolveSpell(spell, { casting: 3, books: 0, skull: false, conviction: 8 }).affected).toBe(true)
  })
})
