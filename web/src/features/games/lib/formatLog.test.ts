import { describe, expect, it } from 'vitest'
import { formatLog } from './formatLog'
import { shortId } from './ids'

const messages: Record<string, string> = {
  'log.turn': 'Tour : {who}',
  'log.statusEffects': 'à résoudre d’abord : {effects}',
  'log.gainItem': 'Objet gagné : {item}',
  'log.hiddenText': 'Texte caché',
  'log.unknown': '{code}',
  'log.answer': 'Réponse : {answer}',
  'prompt.yes': 'Oui',
  'log.scene': 'Scène : {title}',
  'log.story.scene': 'Scène',
  'log.encounter': 'Rencontre : {name}',
  'log.story.encounter': 'Rencontre',
  'log.story.loot': 'Butin {lootLevel}',
  'workshop.loot.mundane': 'Mundane',
  'log.itemAdded': '{item} donné à {owner}',
  'log.itemBought': '{item} acheté {price} or pour {owner}',
  'log.itemUsedToken': '{owner} utilise {item} : jeton {token} en {at}',
  'log.itemOwner.stash': 'la réserve',
  'inventory.pack': 'Sac',
}
const translate = (key: string, args: Record<string, string>) =>
  (messages[key] ?? key).replace(/\{(\w+)\}/g, (_, name: string) => args[name] ?? '')
const has = (key: string) => key in messages

describe('formatLog', () => {
  it('shows a scene as a page of the book, headed by its title', () => {
    const line = formatLog(
      { code: 'scene', text: { en: 'Nightingale crept…' }, args: { title: 'Before the MAST' } },
      'en',
      translate,
      has,
    )

    expect(line.story).toEqual({ kicker: 'Scène', heading: 'Before the MAST' })
    expect(line.text).toBe('Nightingale crept…')
  })

  it('names the scene in the reader’s language when the scenario gives it', () => {
    const entry = {
      code: 'scene',
      text: { en: 'Nightingale crept…', fr: 'Nightingale s’était glissée…' },
      args: { title: 'Before the MAST', 'title.fr': 'Avant le CAMP' },
    }

    expect(formatLog(entry, 'fr', translate, has).story?.heading).toBe('Avant le CAMP')
    expect(formatLog(entry, 'en', translate, has).story?.heading).toBe('Before the MAST')
    expect(formatLog(entry, 'fr', translate, has).text).toBe('Nightingale s’était glissée…')
  })

  it("heads an encounter's introduction with its name and loot level", () => {
    const line = formatLog(
      { code: 'encounter', args: { name: 'The MAST: Day 1', lootLevel: 'mundane' } },
      'en',
      translate,
      has,
    )

    expect(line.story).toEqual({ kicker: 'Rencontre', heading: 'The MAST: Day 1', detail: 'Butin Mundane' })
  })

  it('keeps the other lines plain', () => {
    expect(formatLog({ code: 'hiddenText', args: {} }, 'fr', translate, has).story).toBeUndefined()
  })

  it('names the adventurer whose turn it is', () => {
    const line = formatLog(
      { code: 'turn', args: { card: 'adventurer:Rook', adventurer: 'Rook' } },
      'fr',
      translate,
      has,
    )

    expect(line.title).toBe('Tour : Rook')
    expect(line.tone).toBe('round')
  })

  it('recalls the STATUS Effects to resolve at the start of the turn', () => {
    const line = formatLog(
      { code: 'turn', args: { card: 'adventurer:Rook', adventurer: 'Rook', statusEffects: 'poison' } },
      'fr',
      translate,
      has,
    )

    expect(line.title).toBe('Tour : Rook · à résoudre d’abord : poison')
  })

  it('spells out the initiative card of a combatant turn', () => {
    const line = formatLog({ code: 'turn', args: { card: 'um1:initiative/cave-sickle-1-3' } }, 'fr', translate, has)

    expect(line.title).toBe('Tour : Cave sickle 1 3')
  })

  it('describes an item gained by tier and type', () => {
    const line = formatLog(
      { code: 'gainItem', args: { count: '2', tiers: 'mundane/common', type: 'consumable' } },
      'fr',
      translate,
      has,
    )

    expect(line.title).toBe('Objet gagné : 2 mundane/common consumable')
  })

  it('keeps the scenario text in the reader language, falling back to English', () => {
    const line = formatLog({ code: 'hiddenText', text: { en: 'A chest floats downstream.' } }, 'fr', translate, has)

    expect(line.text).toBe('A chest floats downstream.')
    expect(line.tone).toBe('narrative')
  })

  it('translates a fixed answer', () => {
    const line = formatLog({ code: 'answer', args: { question: 'aiCondition', answer: 'yes' } }, 'fr', translate, has)

    expect(line.title).toBe('Réponse : Oui')
  })

  it('shows the raw code of a line it does not know', () => {
    const line = formatLog({ code: 'somethingNew' }, 'en', translate, has)

    expect(line.title).toBe('somethingNew')
    expect(line.tone).toBe('info')
  })
})

describe('shortId', () => {
  it.each([
    ['um1:combatant/fragor-1-3-common', 'fragor-1-3-common'],
    ['adventurer:Nightingale', 'Nightingale'],
    ['loot:red', 'loot:red'],
  ])('%s → %s', (id, expected) => {
    expect(shortId(id)).toBe(expected)
  })

  it("tells the party's items apart: stash in words, purchase, token placed", () => {
    const line = (code: string, args: Record<string, string>) => formatLog({ code, args }, 'fr', translate, has).title

    expect(line('itemAdded', { item: 'um1:item/long-sword', owner: 'stash' })).toBe('Long sword donné à la réserve')
    expect(line('itemAdded', { item: 'um1:item/long-sword', owner: 'Rook', slot: 'pack', price: '40' })).toBe(
      'Long sword acheté 40 or pour Rook (Sac)',
    )
    expect(
      line('itemUsed', {
        item: 'um1:item/ubiquitous-plank',
        owner: 'Rook',
        token: 'um1:token/combatant/plank',
        at: '3,4',
      }),
    ).toBe('Rook utilise Ubiquitous plank : jeton Plank en 3,4')
  })
})
