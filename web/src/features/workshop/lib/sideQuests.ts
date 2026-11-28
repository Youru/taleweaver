import type { DraftNode } from '../api/types'
import { exitsOf } from './graph'

/**
 * The steps of the Side Quests: everything a Story Round's Side Quest leads to, up to the next Story
 * Round. The books print their stories under an orange header, the main quest's under a teal one.
 */
export function sideQuestSteps(nodes: DraftNode[]): Set<string> {
  const byId = new Map(nodes.map((n) => [n.id, n]))
  const seen = new Set<string>()
  const queue = nodes.flatMap((n) => (n.type === 'storyRound' ? (n.sideQuests ?? []).map((q) => q.node) : []))
  while (queue.length) {
    const id = queue.shift()!
    const node = byId.get(id)
    if (!node || node.type === 'storyRound' || seen.has(id)) continue
    seen.add(id)
    for (const exit of exitsOf(node)) if (exit.target) queue.push(exit.target)
  }
  return seen
}
