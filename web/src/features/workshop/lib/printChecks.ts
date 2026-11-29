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
  | { kind: 'check'; title?: string; body: string; yes: PrintOutcome; no: PrintOutcome; skill?: boolean }
  | { kind: 'cases'; title?: string; body: string; cases: PrintCase[] }

/** One value of a remembered answer and what it leads to ("Nightingale: Continue to …"). */
export interface PrintCase {
  /** Undefined: any other value. */
  label?: string
  outcome: PrintOutcome
}

/** The variable, comparison and value a branch tests when it is a single test. */
function singleTest(action: DraftAction | undefined): { var: string; op: string; value: unknown } | undefined {
  if (action?.do !== 'branch') return undefined
  const tests = action.if as { var?: string; op?: string; value?: unknown }[] | undefined
  const only = tests?.length === 1 ? tests[0] : undefined
  return only?.var && only.op ? { var: only.var, op: only.op, value: only.value } : undefined
}

/**
 * The tests of one variable chained by their NO ("Is it A? NO: is it B?…", "60 or more? NO: 47 or
 * more?…"), each with its YES actions, then what is left when none matches. Undefined for fewer than
 * three cases (values of a remembered answer; thresholds count the last "otherwise").
 */
function caseChain(
  branch: DraftAction,
): { values: { test: { op: string; value: unknown }; then: DraftAction[] }[]; rest: DraftAction[]; equality: boolean } | undefined {
  const first = singleTest(branch)
  if (!first) return undefined
  const equality = first.op === '==' && (typeof first.value === 'string' || typeof first.value === 'number')
  const values: { test: { op: string; value: unknown }; then: DraftAction[] }[] = []
  let at: DraftAction | undefined = branch
  let rest: DraftAction[] = []
  while (at) {
    const test = singleTest(at)!
    values.push({ test, then: (at.then as DraftAction[] | undefined) ?? [] })
    const otherwise: DraftAction[] = (at.else as DraftAction[] | undefined) ?? []
    const next = otherwise.length === 1 ? singleTest(otherwise[0]) : undefined
    const same = next?.var === first.var && (!equality || next.op === '==')
    if (same) at = otherwise[0]
    else {
      rest = otherwise
      at = undefined
    }
  }
  const count = equality ? values.length : values.length + (rest.length ? 1 : 0)
  return count >= 3 ? { values, rest, equality } : undefined
}

const OPS: Record<string, string> = { '>=': '≥', '<=': '≤', '>': '>', '<': '<', '==': '=', '!=': '≠' }

/** Actions the text before them already says ("Mark the Story Flag…"): nothing more to print. */
const SILENT = new Set(['setFlag', 'setVar', 'addVar', 'setInjured', 'setUnselectable', 'askChoice', 'goToNode'])

/** The head of an answer the box already prints ("PASS:", "NO:"…). */
const ANSWER = /^(pass|fail|success|yes|no|réussite|succès|échec|oui|non)\s?:$/i
/** A sentence that only says where to go ("Continue to …", "If Zeke fails, continue to …"). */
const CONTINUE = /^((if|si) [^,.]+, )?(continue|continuez|go|allez|rendez-vous)\b[^.]*\.?$/i

/** Rewards that a text of the same list states, as the books print them. */
const SAID: Record<string, RegExp> = { gainGold: /\bgold\b/i, gainXp: /\bxp\b/i }

/** A check whose every answer only gives Gold or XP: the work of the text before it, not a question. */
function onlyRewards(branch: DraftAction): boolean {
  const ok = (list: DraftAction[] | undefined): boolean =>
    (list ?? []).every((a) => a.do in SAID || (a.do === 'branch' && onlyRewards(a)))
  const then = branch.then as DraftAction[] | undefined
  return !!then?.length && ok(then) && ok(branch.else as DraftAction[] | undefined)
}

/** A reward whose amount a text of the same list states ("The party receives 240 Gold"). */
function said(action: DraftAction, list: DraftAction[]): boolean {
  const word = SAID[action.do]
  const amount = (action.amount as number | undefined) ?? undefined
  if (!word || amount === undefined) return false
  return list.some((x) => {
    const en = (x.text as Record<string, string> | undefined)?.en ?? ''
    return x.do === 'showText' && word.test(en) && en.includes(String(amount))
  })
}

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
      // A reward the text explains how to work out ("Reduce the Gold by 10 for each…"): the text alone
      if (next?.do === 'branch' && onlyRewards(next)) {
        blocks.push({ kind: 'text', ...titled(text) })
        i++
        continue
      }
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
    if (a.do === 'askSkillCheck') {
      // "Skill Check: Zeke, Perception 10", then what a PASS and a FAIL do
      const title = language === 'fr' ? 'Test de compétence :' : 'Skill Check:'
      blocks.push(...check({ do: 'branch', then: a.pass, else: a.fail }, { title, body: describe(a) ?? '' }, true))
      continue
    }
    if (SILENT.has(a.do)) continue
    // A reward the list's text already states ("The party receives 240 Gold") is not repeated
    if (said(a, list)) continue
    const line = describe(a)
    if (line) blocks.push({ kind: 'text', body: line })
  }
  return blocks

  /** The check, then the checks its answers continue to (printed below it). */
  function check(branch: DraftAction, question: { title?: string; body: string }, skill = false): PrintBlock[] {
    const after: PrintBlock[] = []
    const chain = skill ? undefined : caseChain(branch)
    if (chain) {
      // A remembered answer read as a list, as the books print it ("Nightingale: Continue to …")
      const cases: PrintCase[] = chain.values.map(({ test, then }) => {
        if (chain.equality) return { label: String(test.value), outcome: outcome(then) }
        // A threshold reads as the books print it: the text's lead ("60+:") is the case's head
        const led = leading(then)
        return { label: led.label ?? `${OPS[test.op] ?? test.op} ${String(test.value)}`, outcome: outcome(led.actions) }
      })
      if (chain.rest.length) {
        const led = chain.equality ? { actions: chain.rest } : leading(chain.rest)
        cases.push({ ...(led.label ? { label: led.label } : {}), outcome: outcome(led.actions) })
      }
      return [{ kind: 'cases', ...question, cases }, ...after]
    }
    /** The lead of a case's first text ("60+: The party…") as its head, the rest kept as its line. */
    function leading(answer: DraftAction[]): { label?: string; actions: DraftAction[] } {
      const [head, ...others] = answer
      if (head?.do !== 'showText') return { actions: answer }
      const { title, body } = titled(pick(head.text as Record<string, string> | undefined, language) ?? '')
      if (!title) return { actions: answer }
      return { label: title.replace(/\s?:$/, ''), actions: [{ ...head, text: { en: body, fr: body } }, ...others] }
    }
    function outcome(answer: DraftAction[] | undefined): PrintOutcome {
      const nested = printBlocks(answer, language, describe, target)
      const goto = (answer ?? []).find((x) => x.do === 'goToNode')?.node
      const checks = nested.filter((b) => b.kind !== 'text')
      after.push(...checks)
      // The box already says the answer ("PASS:" under "Pass") and where it leads ("Continue to X, p. 4")
      const lines = nested
        .filter((b) => b.kind === 'text')
        .map((b) => (b.title && !ANSWER.test(b.title) ? `${b.title} ${b.body}` : b.body))
      if (goto && lines.length && CONTINUE.test(lines.at(-1)!)) lines.pop()
      return {
        lines,
        ...(goto ? { to: target(goto) } : {}),
        ...(checks.length && !goto ? { below: true } : {}),
      }
    }
    const yes = outcome(branch.then as DraftAction[] | undefined)
    const no = outcome(branch.else as DraftAction[] | undefined)
    return [{ kind: 'check', ...question, yes, no, ...(skill ? { skill } : {}) }, ...after]
  }
}
