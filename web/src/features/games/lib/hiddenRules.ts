import type { ScenarioNode } from '@/features/scenarios'

/** Whether an action somewhere under `value` reads this hidden rule. */
function reads(value: unknown, rule: string): boolean {
  if (Array.isArray(value)) return value.some((v) => reads(v, rule))
  if (!value || typeof value !== 'object') return false
  const action = value as Record<string, unknown>
  return (action.do === 'readHiddenRule' && action.rule === rule) || Object.values(action).some((v) => reads(v, rule))
}

/**
 * The hidden rules the app never reads by itself: their moment is only seen at the table ("the first time she is
 * hurt", the colour of a die), so the GM reads them. The A or B of another rule comes with it.
 * `byHand`: the scenario leaves a rule to the GM too, even when an action reads it.
 */
export function rulesReadByHand(node: ScenarioNode | undefined) {
  return (node?.hiddenRules ?? []).filter((rule) => rule.byHand || (!rule.partOf && !reads(node, rule.id)))
}
