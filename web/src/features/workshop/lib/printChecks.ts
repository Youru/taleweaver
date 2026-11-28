import type { Language } from '@/shared/lib/localized'
import { pick } from '@/shared/lib/localized'
import type { DraftAction } from '../api/types'

/** What one answer of a check does: its lines, then the step it continues to (or the check below). */
export interface PrintOutcome {
  lines: string[]
  to?: string
  /** It continues to the next check printed below. */
  below?: boolean
}

/**
 * The mechanics of a step as the books print them: a boxed notice ("New Story Flag: Mark…"), or a
 * check with its YES and NO ("Flag Check: Does the party have…? YES: Continue to …").
 */
export type PrintBlock =
  | { kind: 'text'; title?: string; body: string }
  | { kind: 'check'; title?: string; body: string; yes: PrintOutcome; no: PrintOutcome }

/** Actions the text before them already says ("Mark the Story Flag…"): nothing more to print. */
const SILENT = new Set(['setFlag', 'setVar', 'addVar', 'setInjured', 'setUnselectable', 'askChoice', 'goToNode'])

/** "Flag Check: Does the party…?" → its title and its body; a text without a short title is all body. */
export function titled(text: string): { title?: string; body: string } {
  const m = /^([^.:!?]{2,40}?\s?:)\s+(.+)$/s.exec(text)
  return m?.[1] && m[2] ? { title: m[1], body: m[2].charAt(0).toUpperCase() + m[2].slice(1) } : { body: text }
}

/**
 * The blocks of a list of actions. `describe` words an action the books do not print as a text
 * (undefined: nothing to print); `target` words a step ("Continue to X, p. 4").
 */
export function printBlocks(
  actions: DraftAction[] | undefined,
  language: Language,
  describe: (action: DraftAction) => string | undefined,
  target: (id: string) => string,
): PrintBlock[] {
  const blocks: PrintBlock[] = []
  const list = actions ?? []
  for (let i = 0; i < list.length; i++) {
    const a = list[i]!
    const next = list[i + 1]
    if (a.do === 'showText') {
      const text = pick(a.text as Record<string, string> | undefined, language)
      if (!text) continue
      // A text followed by a check is the check's question
      if (next?.do === 'branch') {
        blocks.push(...check(next, titled(text)))
        i++
      } else blocks.push({ kind: 'text', ...titled(text) })
      continue
    }
    if (a.do === 'branch') {
      blocks.push(...check(a, { body: '' }))
      continue
    }
    if (SILENT.has(a.do)) continue
    const line = describe(a)
    if (line) blocks.push({ kind: 'text', body: line })
  }
  return blocks

  /** The check, then the checks its answers continue to (printed below it). */
  function check(branch: DraftAction, question: { title?: string; body: string }): PrintBlock[] {
    const after: PrintBlock[] = []
    const outcome = (answer: DraftAction[] | undefined): PrintOutcome => {
      const nested = printBlocks(answer, language, describe, target)
      const goto = (answer ?? []).find((x) => x.do === 'goToNode')?.node
      const checks = nested.filter((b) => b.kind === 'check')
      after.push(...checks)
      return {
        lines: nested.filter((b) => b.kind === 'text').map((b) => (b.title ? `${b.title} ${b.body}` : b.body)),
        ...(goto ? { to: target(goto) } : {}),
        ...(checks.length && !goto ? { below: true } : {}),
      }
    }
    const yes = outcome(branch.then as DraftAction[] | undefined)
    const no = outcome(branch.else as DraftAction[] | undefined)
    return [{ kind: 'check', ...question, yes, no }, ...after]
  }
}
