import { computed, ref, toValue, watch, type MaybeRefOrGetter } from 'vue'
import type { Suggestion } from './conditions'

/** The pending question as the auto mode sees it: an AI step of one figure. */
export interface AutoPrompt {
  kind: string
  instance?: string
  question?: Record<string, string>
}

/** A step the auto mode answered "no" by itself, shown to the GM with its reason. */
export interface Skipped {
  key: string
  instance: string
  question: Record<string, string>
  suggestion: Suggestion
  /** The question that came right after it: while it is still pending, the step can be taken back. */
  next?: string
}

/** One step of one figure at one point of the game: the same key comes back after an undo. */
export function promptKey(prompt: AutoPrompt, at: number): string {
  return `${at}|${prompt.instance ?? ''}|${prompt.question?.en ?? Object.values(prompt.question ?? {})[0] ?? ''}`
}

/**
 * Whether the auto mode answers this step by itself: only an AI step the board is sure is false. A true step is
 * the one to play (the GM sees it, and it spares the round its Urgency); a step the board cannot read, a figure off
 * the table or a step the GM took back stays the GM's.
 */
export function answersAlone(
  prompt: AutoPrompt | undefined,
  suggestion: Suggestion | undefined,
  held: ReadonlySet<string>,
  at: number,
): boolean {
  return (
    prompt?.kind === 'aiCondition' &&
    !!prompt.instance &&
    suggestion?.answer === false &&
    !held.has(promptKey(prompt, at))
  )
}

/**
 * The AI's auto mode: walks through the false steps of a combatant's card, answering "no" with the board's reason,
 * and stops on the step to play or wherever the board is not sure. The steps it passed stay listed until the turn
 * changes; the last one can be taken back (undo), and that step then waits for the GM.
 */
export function useAutoAnswer(options: {
  enabled: MaybeRefOrGetter<boolean>
  prompt: MaybeRefOrGetter<AutoPrompt | undefined>
  suggestion: MaybeRefOrGetter<Suggestion | undefined>
  /** Something else first: a command under way, a reaction to settle. */
  blocked: MaybeRefOrGetter<boolean>
  /** The game's log length: the point of the game, the same after an undo. */
  at: MaybeRefOrGetter<number>
  /** The turn under way: the passed steps are forgotten when it changes. */
  turn: MaybeRefOrGetter<string>
  answer: () => void
  undo: () => void
}) {
  const skipped = ref<Skipped[]>([])
  const held = new Set<string>()
  let sent: string | undefined

  watch(
    () => toValue(options.turn),
    () => {
      skipped.value = []
    },
  )

  watch(
    () =>
      [
        toValue(options.enabled),
        toValue(options.prompt),
        toValue(options.suggestion),
        toValue(options.blocked),
        toValue(options.at),
      ] as const,
    ([enabled, prompt, suggestion, blocked, at]) => {
      const current = prompt ? promptKey(prompt, at) : `none|${at}`
      const last = skipped.value.at(-1)
      if (last && last.next === undefined && current !== last.key && !blocked) last.next = current
      if (!enabled || blocked || !prompt || !suggestion) return
      if (!answersAlone(prompt, suggestion, held, at)) return
      const key = promptKey(prompt, at)
      if (key === sent) return
      sent = key
      skipped.value = [
        ...skipped.value,
        { key, instance: prompt.instance!, question: { ...prompt.question }, suggestion },
      ]
      options.answer()
    },
    { immediate: true },
  )

  /** Takes back the last step passed: it is asked again, and the GM answers it. */
  function correct() {
    const last = skipped.value.at(-1)
    if (!last) return
    held.add(last.key)
    sent = undefined
    skipped.value = skipped.value.slice(0, -1)
    options.undo()
  }

  /** The last step passed can be taken back only while nothing else was answered since. */
  const correctable = computed(() => {
    const last = skipped.value.at(-1)
    const prompt = toValue(options.prompt)
    const at = toValue(options.at)
    return !!last && last.next === (prompt ? promptKey(prompt, at) : `none|${at}`)
  })

  return { skipped, correct, correctable }
}
