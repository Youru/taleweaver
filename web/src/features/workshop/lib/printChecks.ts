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
  | { kind: 'cases'; title?: string; body: string; cases: PrintCase[] }

/** One value of a remembered answer and what it leads to ("Nightingale: Continue to …"). */
export interface PrintCase {
  /** Undefined: any other value. */
  label?: string
  outcome: PrintOutcome
}

/** The variable and value a branch tests when it is a single "is it X?" test. */
function equalsTest(action: DraftAction | undefined): { var: string; value: unknown } | undefined {
  if (action?.do !== 'branch') return undefined
  const tests = action.if as { var?: string; op?: string; value?: unknown }[] | undefined
  const only = tests?.length === 1 ? tests[0] : undefined
  return only?.var && only.op === '==' && typeof only.value === 'string' ? { var: only.var, value: only.value } : undefined
}

/**
 * The tests of one remembered answer chained by their NO ("Is it A? NO: is it B?…"), each with its
 * YES actions, then what is left when none matches; undefined for fewer than three values.
 */
function caseChain(branch: DraftAction): { values: [string, DraftAction[]][]; rest: DraftAction[] } | undefined {
  const first = equalsTest(branch)
  if (!first) return undefined
  const values: [string, DraftAction[]][] = []
  let at: DraftAction | undefined = branch
  let rest: DraftAction[] = []
  while (at) {
    values.push([String((at.if as { value: unknown }[])[0]!.value), (at.then as DraftAction[] | undefined) ?? []])
    const otherwise: DraftAction[] = (at.else as DraftAction[] | undefined) ?? []
    const next = otherwise.length === 1 ? equalsTest(otherwise[0]) : undefined
    if (next?.var === first.var) at = otherwise[0]
    else {
      rest = otherwise
      at = undefined
    }
  }
  return values.length >= 3 ? { values, rest } : undefined
}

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
    const chain = caseChain(branch)
    if (chain) {
      // A remembered answer read as a list, as the books print it ("Nightingale: Continue to …")
      const cases: PrintCase[] = chain.values.map(([label, then]) => ({ label, outcome: outcome(then) }))
      if (chain.rest.length) cases.push({ outcome: outcome(chain.rest) })
      return [{ kind: 'cases', ...question, cases }, ...after]
    }
    function outcome(answer: DraftAction[] | undefined): PrintOutcome {
      const nested = printBlocks(answer, language, describe, target)
      const goto = (answer ?? []).find((x) => x.do === 'goToNode')?.node
      const checks = nested.filter((b) => b.kind !== 'text')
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
