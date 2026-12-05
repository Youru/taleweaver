import type { Scenario, ScenarioNode } from '@/features/scenarios'

/** The Story Round the API adds before a company's contract (CompanyContract.ShopNode): not in the scenario file. */
export const companyShopNode = 'company-shop'

const levels = ['mundane', 'common', 'uncommon', 'rare']

/** The Loot Level of a Rank, as the API gives it (Rank 1 Mundane, 2 Common, 3-4 Uncommon, 5+ Rare). */
export function lootLevelOfRank(rank: number): string {
  return rank <= 1 ? 'mundane' : rank === 2 ? 'common' : rank <= 4 ? 'uncommon' : 'rare'
}

/**
 * The company's Shop and Train before a contract, as the API builds it: the contract's Store, or for a Bounty without
 * one the Store of its Rank.
 */
export function companyShop(scenario: Scenario, rank: number): ScenarioNode {
  const level = lootLevelOfRank(rank)
  const store = scenario.store ?? {
    items: [{ tiers: levels.slice(0, levels.indexOf(level) + 1), types: [] }],
    upgrades: true,
    unique: { tier: level, count: 1 },
  }
  return {
    id: companyShopNode,
    type: 'storyRound',
    name: { en: 'The Vanguard’s office', fr: 'Le bureau du Vanguard' },
    tokens: {},
    endConditions: [],
    store,
    ventureForth: [{ node: scenario.start, label: scenario.title }],
  }
}
