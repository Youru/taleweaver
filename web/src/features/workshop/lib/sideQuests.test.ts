import { describe, expect, it } from 'vitest'
import type { DraftNode } from '../api/types'
import { sideQuestSteps } from './sideQuests'

describe('side quest steps', () => {
  it('run from a Side Quest to the next Story Round', () => {
    const nodes: DraftNode[] = [
      { id: 'camp', type: 'storyRound', sideQuests: [{ node: 'q1' }], ventureForth: [{ node: 'main' }] },
      { id: 'q1', type: 'scene', next: 'q2' },
      { id: 'q2', type: 'scene', next: 'camp' },
      { id: 'main', type: 'scene', next: 'camp' },
    ]
    expect([...sideQuestSteps(nodes)]).toEqual(['q1', 'q2'])
  })
})
