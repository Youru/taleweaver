import { describe, expect, it, vi } from 'vitest'
import { nextTick, ref } from 'vue'
import { answersAlone, promptKey, useAutoAnswer, type AutoPrompt } from './autoAnswer'
import type { Suggestion } from './conditions'

const step = (q: string): AutoPrompt => ({ kind: 'aiCondition', instance: 'bandit-1', question: { en: q } })
const no: Suggestion = { answer: false, reason: { key: 'noOpponent', args: {} } }
const yes: Suggestion = { answer: true, reason: { key: 'within', args: { list: 'Mira' } } }

describe('answersAlone', () => {
  it('passes only a step the board is sure is false', () => {
    expect(answersAlone(step('a'), no, new Set(), 3)).toBe(true)
    expect(answersAlone(step('a'), yes, new Set(), 3)).toBe(false)
    expect(answersAlone(step('a'), undefined, new Set(), 3)).toBe(false)
    expect(answersAlone({ kind: 'choice', instance: 'x' }, no, new Set(), 3)).toBe(false)
  })
  it('leaves a step taken back to the GM', () => {
    expect(answersAlone(step('a'), no, new Set([promptKey(step('a'), 3)]), 3)).toBe(false)
  })
})

describe('useAutoAnswer', () => {
  it('answers the false steps, stops on the true one, and a correction holds the step', async () => {
    const prompt = ref<AutoPrompt | undefined>(step('a'))
    const suggestion = ref<Suggestion | undefined>(no)
    const enabled = ref(true)
    const answer = vi.fn()
    const undo = vi.fn()
    const auto = useAutoAnswer({ enabled, prompt, suggestion, blocked: false, at: 5, turn: 't', answer, undo })
    expect(answer).toHaveBeenCalledTimes(1)
    prompt.value = step('b')
    suggestion.value = yes
    await nextTick()
    expect(answer).toHaveBeenCalledTimes(1)
    expect(auto.skipped.value).toHaveLength(1)
    expect(auto.correctable.value).toBe(true)
    auto.correct()
    expect(undo).toHaveBeenCalled()
    prompt.value = step('a')
    suggestion.value = no
    await nextTick()
    expect(answer).toHaveBeenCalledTimes(1)
  })
  it('does nothing when off', () => {
    const answer = vi.fn()
    useAutoAnswer({
      enabled: false,
      prompt: step('a'),
      suggestion: no,
      blocked: false,
      at: 1,
      turn: 't',
      answer,
      undo: vi.fn(),
    })
    expect(answer).not.toHaveBeenCalled()
  })
})
