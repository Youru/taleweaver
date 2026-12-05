import type { CompanyRule } from '../api/types'

export const rules: CompanyRule[] = ['ordered', 'free', 'epic']

const firsts = [
  'Iron',
  'Crimson',
  'Silent',
  'Golden',
  'Ashen',
  'Wandering',
  'Lantern',
  'Copper',
  'Midnight',
  'Stubborn',
]
const seconds = ['Lanterns', 'Blades', 'Owls', 'Foxes', 'Hammers', 'Ravens', 'Wardens', 'Hounds', 'Keys', 'Thorns']

/** A company name proposed at random (crawl-spec §3 bis, screen 2): the GM may change it. */
export function randomCompanyName(random: () => number = Math.random): string {
  const at = (list: string[]) => list[Math.floor(random() * list.length) % list.length]!
  return `The ${at(firsts)} ${at(seconds)}`
}

/** The Ranks a new company may start at: Epic starts at 1 (rulebook, Epic Dungeon Crawl). */
export function startRanks(rule: CompanyRule, ranks: number[]): number[] {
  const offered = ranks.length ? ranks : [1]
  return rule === 'epic' ? offered.filter((r) => r === 1).concat(offered.includes(1) ? [] : [1]) : offered
}

/** The Vanguard insignia of a Rank, as text until the book's pictures are available (B4): one chevron per Rank. */
export function insignia(rank: number): string {
  return '▲'.repeat(Math.max(1, Math.min(rank, 7)))
}

/** Total XP of a party, to show its progression. */
export function totalXp(party: { xp: number }[] | undefined | null): number {
  return (party ?? []).reduce((sum, a) => sum + a.xp, 0)
}

/** The end of an Epic run (the book's final tally): Ranks won, contracts, gains, adventurers. */
export function epicRecap(company: {
  chronicle: { rank: number; outcome: string; goldGained: number; xpGained: number }[]
  party?: { party: { name: string; xp: number }[] } | null
}) {
  const wins = company.chronicle.filter((e) => e.outcome === 'success')
  const ranksWon = [...new Set(wins.map((e) => e.rank))].sort((a, b) => a - b)
  const last = company.chronicle.at(-1)
  return {
    won: last?.outcome === 'success',
    ranksWon,
    highestRank: ranksWon.at(-1) ?? 0,
    lastRank: last?.rank ?? 1,
    successes: wins.length,
    failures: company.chronicle.filter((e) => e.outcome === 'gameOver').length,
    gold: company.chronicle.reduce((sum, e) => sum + e.goldGained, 0),
    xp: company.chronicle.reduce((sum, e) => sum + e.xpGained, 0),
    adventurers: (company.party?.party ?? []).map((a) => ({ name: a.name, xp: a.xp })),
  }
}
