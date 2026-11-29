/**
 * What a scenario is (mirrors ScenarioChecker.ScenarioKinds): a chapter of a followed story (Act 1, 2,
 * 3), a standalone adventure, a Bounty (played only from a story's Story Round, by its difficulty from
 * 1 to 5), a Crawl (a mode for later).
 */
export const SCENARIO_KINDS = ['story', 'standalone', 'bounty', 'crawl'] as const
export type ScenarioKind = (typeof SCENARIO_KINDS)[number]

