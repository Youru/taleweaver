import { describe, expect, it } from 'vitest'
import type { Scenario } from '@/features/scenarios'
import { companyShop, lootLevelOfRank } from './companyShop'

const bounty = { id: 'b', title: { en: 'B' }, start: 'intro', nodes: [] } as Scenario

describe('companyShop', () => {
  it('sells a Bounty the Store of its Rank', () => {
    const shop = companyShop(bounty, 3)
    expect(shop.store?.items[0]?.tiers).toEqual(['mundane', 'common', 'uncommon'])
    expect(shop.store?.unique?.tier).toBe('uncommon')
    expect(shop.ventureForth?.[0]?.node).toBe('intro')
  })

  it('keeps a contract its own Store', () => {
    const store = { items: [{ tiers: ['mundane'], types: [] }] }
    expect(companyShop({ ...bounty, store }, 5).store).toBe(store)
    expect(lootLevelOfRank(7)).toBe('rare')
  })

  it("sells an Epic run's Buy Round at the Rank's Loot Level, not the contract's Store", () => {
    const store = { items: [{ tiers: ['mundane'], types: [] }] }
    const shop = companyShop({ ...bounty, store }, 2, 'epic')
    expect(shop.store).not.toBe(store)
    expect(shop.store?.unique?.tier).toBe('common')
  })
})
