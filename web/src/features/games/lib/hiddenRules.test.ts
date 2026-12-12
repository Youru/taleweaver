import { describe, expect, it } from 'vitest'
import type { ScenarioNode } from '@/features/scenarios'
import { rulesReadByHand } from './hiddenRules'

describe('rulesReadByHand', () => {
  it('keeps the rules that no action reads, even when an event waits for them', () => {
    const node = {
      id: 'fight',
      type: 'encounter',
      tokens: {},
      endConditions: [],
      hiddenRules: [{ id: 'by-event' }, { id: 'by-choice' }, { id: 'both', byHand: true }, { id: 'by-hand' }, { id: 'by-hand-a', partOf: 'by-hand' }],
      events: [
        { id: 'one', actions: [{ do: 'readHiddenRule', rule: 'by-event' }, { do: 'readHiddenRule', rule: 'both' }] },
        {
          id: 'two',
          actions: [{ do: 'askChoice', options: [{ actions: [{ do: 'readHiddenRule', rule: 'by-choice' }] }] }],
        },
        { id: 'three', trigger: { on: 'hiddenRuleRead', rule: 'by-hand' }, actions: [] },
      ],
    } as unknown as ScenarioNode

    expect(rulesReadByHand(node).map((r) => r.id)).toEqual(['both', 'by-hand'])
    expect(rulesReadByHand(undefined)).toEqual([])
  })
})
