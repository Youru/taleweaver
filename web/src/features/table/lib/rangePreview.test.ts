import { describe, expect, it } from 'vitest'
import type { CatalogItem } from '@/features/catalog'
import type { AdventurerState } from '@/features/games'
import { rangedWeapons } from './rangePreview'

const item = (id: string, attack: string, range?: number, back?: { attack: string; range?: number }) =>
  ({ id, name: { en: id }, stats: { attack, range }, backSide: back && { stats: back } }) as unknown as CatalogItem

describe('rangedWeapons', () => {
  const catalog = [item('bow', 'ranged', 4), item('sword', 'melee'), item('sling', 'ranged', 2), item('pair', 'either')]

  it('lists the Ranged Weapons carried, longest Range first', () => {
    const remi = { equipped: [{ item: 'sling' }, { item: 'sword' }, { item: 'bow' }, { item: 'pair' }] }
    expect(rangedWeapons(remi as unknown as AdventurerState, catalog)).toEqual([
      { item: 'bow', range: 4 },
      { item: 'sling', range: 2 },
    ])
  })

  it('reads the back of a flipped card', () => {
    const flip = [item('staff', 'melee', undefined, { attack: 'ranged', range: 3 })]
    const remi = { equipped: [{ item: 'staff', flipped: true }] }
    expect(rangedWeapons(remi as unknown as AdventurerState, flip)).toEqual([{ item: 'staff', range: 3 }])
  })

  it('finds none on a melee fighter', () => {
    expect(rangedWeapons({ equipped: [{ item: 'sword' }] } as unknown as AdventurerState, catalog)).toEqual([])
  })
})
