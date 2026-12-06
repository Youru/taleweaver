import { existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { parseCondition } from './conditions'
import { parseInstruction } from './instructions'

/**
 * How much of the game's AI cards the helper (and so the auto mode) understands: every step of every combatant of
 * the packs, when the game's content sits next to the app (packs/ of the private repository; skipped otherwise).
 * Writes obj/ai-audit/coverage.md: per card, the steps read from the board and those left to the GM. Ids and counts
 * only, the wordings left to the GM grouped by shape, so that the report quotes as little of the cards as it can.
 */
// Run from taleweaver/web
const packs = resolve(process.cwd(), '../../packs') + '/'
const out = resolve(process.cwd(), '../obj/ai-audit') + '/'

interface Step {
  condition: { text?: Record<string, string>; kind: string }
  instructions?: { text?: Record<string, string> }[]
}
interface Card {
  id: string
  aiSteps?: Step[]
}

function cards(): Card[] {
  return readdirSync(packs, { withFileTypes: true })
    .filter((d) => d.isDirectory() && existsSync(`${packs}${d.name}/combatants.json`))
    .flatMap((d) => {
      const json = JSON.parse(readFileSync(`${packs}${d.name}/combatants.json`, 'utf8')) as
        Card[] | { combatants: Card[] }
      return Array.isArray(json) ? json : json.combatants
    })
}

/** A wording with its numbers taken out: "Is there an opponent within Range #?" */
const shape = (text: string) => text.replace(/\d+/g, '#').replace(/\s+/g, ' ').trim()

describe.skipIf(!existsSync(packs))('AI coverage of the game content', () => {
  it('reads the cards and writes the report', () => {
    const all = cards().filter((c) => c.aiSteps?.length)
    const rows: string[] = []
    const unknownConditions = new Map<string, number>()
    const unknownInstructions = new Map<string, number>()
    let asked = 0
    let read = 0
    let given = 0
    let worked = 0
    for (const card of all) {
      let cAsked = 0
      let cRead = 0
      let cGiven = 0
      let cWorked = 0
      for (const step of card.aiSteps!) {
        const text = step.condition.text?.en ?? ''
        if (step.condition.kind === 'ask') {
          cAsked++
          expect(() => parseCondition(text)).not.toThrow()
          if (parseCondition(text)) cRead++
          else unknownConditions.set(shape(text), (unknownConditions.get(shape(text)) ?? 0) + 1)
        }
        for (const i of step.instructions ?? []) {
          const t = i.text?.en ?? ''
          if (!t) continue
          cGiven++
          if (parseInstruction(t).length) cWorked++
          else unknownInstructions.set(shape(t).slice(0, 60), (unknownInstructions.get(shape(t).slice(0, 60)) ?? 0) + 1)
        }
      }
      asked += cAsked
      read += cRead
      given += cGiven
      worked += cWorked
      rows.push(`| ${card.id} | ${cRead}/${cAsked} | ${cWorked}/${cGiven} |`)
    }
    const pct = (a: number, b: number) => (b ? Math.round((a / b) * 100) : 100)
    const top = (m: Map<string, number>, n: number) =>
      [...m]
        .sort((a, b) => b[1] - a[1])
        .slice(0, n)
        .map(([k, v]) => `| ${v} | ${k.replace(/\|/g, '/')} |`)
    const report = [
      '# Couverture de l’IA (généré, non versionné)',
      '',
      `${all.length} cartes. Conditions lues depuis la table : **${read}/${asked}** (${pct(read, asked)} %). ` +
        `Instructions dont l’aide calcule une cible ou un déplacement : **${worked}/${given}** (${pct(worked, given)} %).`,
      '',
      '## Conditions laissées au MJ, par forme (les plus fréquentes)',
      '',
      '| Cartes | Forme |',
      '|---|---|',
      ...top(unknownConditions, 200),
      '',
      '## Instructions sans calcul, par début (les plus fréquentes)',
      '',
      '| Fois | Début |',
      '|---|---|',
      ...top(unknownInstructions, 400),
      '',
      '## Par carte (conditions lues, instructions calculées)',
      '',
      '| Carte | Conditions | Instructions |',
      '|---|---|---|',
      ...rows.sort(),
      '',
    ].join('\n')
    mkdirSync(out, { recursive: true })
    writeFileSync(`${out}coverage.md`, report)
    expect(all.length).toBeGreaterThan(0)
  })
})
