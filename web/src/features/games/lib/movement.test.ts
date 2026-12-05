import { describe, expect, it } from 'vitest'
import type { CatalogDiscipline, CatalogItem } from '@/features/catalog'
import { adventurerMovement } from './movement'

const item = (id: string, tags: string[], movement?: number) =>
  ({ id, name: { en: id }, tags, stats: movement ? { movement } : null }) as unknown as CatalogItem
const items = [item('boots', [], 1), item('plate', ['HEAVY']), item('wings', ['FLIGHT'])]
const disciplines = [{ id: 'tatva', movement: 1 }] as unknown as CatalogDiscipline[]

describe('adventurerMovement', () => {
  it('adds the equipped cards and disciplines, takes 1 per HEAVY card', () => {
    const m = adventurerMovement(
      {
        equipped: [
          { id: 'i1', item: 'boots', flipped: false },
          { id: 'i2', item: 'plate', flipped: false },
        ],
        disciplines: [{ id: 'tatva', xp: 0 }],
      },
      { movement: 5 },
      items,
      disciplines,
    )
    expect(m?.total).toBe(6)
    expect(m?.heavy).toBe(1)
    expect(m?.flight).toBe(false)
  })

  it('ignores a Flipped discipline and reads FLIGHT', () => {
    const m = adventurerMovement(
      { equipped: [{ id: 'i1', item: 'wings', flipped: false }], disciplines: [{ id: 'tatva', xp: 0 }], flippedCards: ['tatva'] },
      { movement: 5 },
      items,
      disciplines,
    )
    expect(m?.total).toBe(5)
    expect(m?.flight).toBe(true)
  })
})
