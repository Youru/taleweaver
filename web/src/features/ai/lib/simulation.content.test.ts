import { existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { messages } from '@/shared/i18n/messages'
import { answersAlone } from './autoAnswer'
import { opponentsOf, parseCondition, suggest, type Suggestion } from './conditions'
import { between, key, reachable, sight, type Board, type BoardFigure, type Terrain } from './grid'
import { parseInstruction, planTurn } from './instructions'

/**
 * The auto mode on random boards: every AI card of the game's content (packs/ of the private repository; skipped
 * otherwise) plays on seeded boards with Terrain, holes, Elevation, allies and adventurers placed at random. The
 * auto mode walks down the card as on the GM's screen; what the helper says is checked against the rules it claims
 * to follow. Writes obj/ai-audit/simulation.md: findings by card and kind, with the seed to replay them.
 */
const packs = resolve(process.cwd(), '../../packs') + '/'
const out = resolve(process.cwd(), '../obj/ai-audit') + '/'
const BOARDS = 60
const SIZE = 12

interface Step {
  condition: { text?: Record<string, string>; kind: string }
  instructions?: { text?: Record<string, string> }[]
  continueDown?: boolean
}
interface Card {
  id: string
  stats?: { movement?: number | string }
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
    .filter((c) => c.aiSteps?.length)
}

/** Mulberry32: the same seed, the same board. */
function random(seed: number) {
  let a = seed >>> 0
  return () => {
    a = (a + 0x6d2b79f5) >>> 0
    let t = a
    t = Math.imul(t ^ (t >>> 15), t | 1)
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61)
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
}

const TERRAINS: Terrain[] = ['obstructing', 'hindering', 'water', 'dangerous', 'muck']
const EFFECTS = ['darkness', 'poison', 'barrier', 'haste', 'disease']

function randomBoard(seed: number): { board: Board; acting: BoardFigure } {
  const r = random(seed)
  const pick = <T>(items: T[]) => items[Math.floor(r() * items.length)]!
  const squares = new Set<string>()
  const terrain = new Map<string, Terrain>()
  const elevation = new Map<string, number>()
  for (let x = 0; x < SIZE; x++)
    for (let y = 0; y < SIZE; y++) {
      if (r() < 0.05) continue
      squares.add(key({ x, y }))
      if (r() < 0.1) terrain.set(key({ x, y }), pick(TERRAINS))
    }
  // A few raised areas
  for (let n = Math.floor(r() * 3); n > 0; n--) {
    const x0 = Math.floor(r() * SIZE)
    const y0 = Math.floor(r() * SIZE)
    const level = 2 + Math.floor(r() * 2)
    for (let x = x0; x < Math.min(SIZE, x0 + 3); x++)
      for (let y = y0; y < Math.min(SIZE, y0 + 3); y++) elevation.set(key({ x, y }), level)
  }
  const taken = new Set<string>()
  const free = () => {
    for (;;) {
      const c = { x: Math.floor(r() * SIZE), y: Math.floor(r() * SIZE) }
      const k = key(c)
      if (squares.has(k) && !taken.has(k) && terrain.get(k) !== 'obstructing') {
        taken.add(k)
        return c
      }
    }
  }
  const figure = (id: string, side: string, i: number): BoardFigure => ({
    id,
    name: id,
    side,
    position: free(),
    size: 1,
    damage: r() < 0.4 ? 1 + Math.floor(r() * 6) : 0,
    initiative: i,
    effects: r() < 0.2 ? [pick(EFFECTS)] : [],
  })
  const acting = figure('acting', 'combatant', 0)
  const figures = [acting]
  for (let i = Math.floor(r() * 3); i > 0; i--) figures.push(figure(`ally-${i}`, 'combatant', i))
  for (let i = 1 + Math.floor(r() * 4); i > 0; i--) figures.push(figure(`adventurer:${i}`, 'adventurer', 10 + i))
  return { board: { squares, figures, terrain, elevation }, acting }
}

interface Finding {
  card: string
  kind: string
  seed: number
  detail: string
}

const reasons = (lang: 'fr' | 'en') => (messages[lang].ai as unknown as { reason: Record<string, string> }).reason

describe.skipIf(!existsSync(packs))('AI auto mode on random boards', () => {
  it('plays every card and writes the report', () => {
    const findings: Finding[] = []
    const stats = { moves: 0, attacks: 0, turns: 0, alone: 0, stoppedTrue: 0, stoppedUnknown: 0, played: 0 }
    const all = cards()
    for (const card of all) {
      const movement = typeof card.stats?.movement === 'number' ? card.stats.movement : undefined
      for (let n = 0; n < BOARDS; n++) {
        const seed = n * 7919 + card.id.length
        const { board, acting } = randomBoard(seed)
        const note = (kind: string, detail: string) => findings.push({ card: card.id, kind, seed, detail })
        stats.turns++
        // The auto mode walks down: "no" alone on a sure false step, stops elsewhere
        const given: string[] = []
        for (const step of card.aiSteps!) {
          const text = step.condition.text?.en ?? ''
          let s: Suggestion | undefined
          if (step.condition.kind === 'ask') {
            const parsed = parseCondition(text)
            try {
              s = parsed ? suggest(parsed, board, acting, movement) : undefined
            } catch (e) {
              note('erreur (condition)', `${text} : ${String(e)}`)
              break
            }
            if (s) {
              if (!(s.reason.key in reasons('fr')) || !(s.reason.key in reasons('en')))
                note('raison sans libellé', s.reason.key)
              if (Object.values(s.reason.args).some((v) => v === undefined || Number.isNaN(v)))
                note('raison incomplète', `${s.reason.key} ${JSON.stringify(s.reason.args)}`)
            }
            const prompt = { kind: 'aiCondition', instance: acting.id, question: { en: text } }
            if (answersAlone(prompt, s, new Set(), 0)) {
              stats.alone++
              continue
            }
            if (s) stats.stoppedTrue++
            else stats.stoppedUnknown++
            // Past this point the GM answers: the bench plays the suggestion, "yes" when unknown
            if (s && !s.answer) continue
          }
          stats.played++
          for (const i of step.instructions ?? []) given.push(i.text?.en ?? '')
          // "Is there an opponent within Range N?" then an Attack: the Attack must find whom the condition saw
          const parsed = parseCondition(text)
          if (parsed?.kind === 'opponentsWithin' && s?.answer && parsed.max > 1 && parsed.max < 999) {
            const attack = parseInstruction(step.instructions?.[0]?.text?.en ?? '').find((a) => a.kind === 'attack')
            if (attack && attack.kind === 'attack' && !attack.spell && attack.range >= parsed.max) {
              const [advice] = planTurn([step.instructions![0]!.text!.en!], { board, acting, movement })
              const plan = advice?.find((a) => a.kind === 'attack')
              if (plan?.kind === 'attack' && !plan.candidates.length)
                note(
                  'condition vraie, attaque sans cible',
                  `${text} → ${step.instructions![0]!.text!.en!.slice(0, 50)}`,
                )
            }
          }
          if (!step.continueDown) break
        }
        // The plan of the instructions given: moves the rules allow, targets in Range and Line of Sight
        let plans
        try {
          plans = planTurn(given, { board, acting, movement })
        } catch (e) {
          note('erreur (instructions)', String(e))
          continue
        }
        let at = acting.position
        plans.forEach((advices, i) => {
          for (const a of advices) {
            if (a.kind === 'move') {
              stats.moves++
              const k = key(a.to)
              const other = board.figures.find((f) => f.id !== acting.id && key(f.position) === k)
              if (!board.squares.has(k)) note('déplacement hors du plateau', given[i]!.slice(0, 60))
              else if (board.terrain?.get(k) === 'obstructing')
                note('déplacement dans un terrain bloquant', given[i]!.slice(0, 60))
              else if (other && !/swap|leap/i.test(given[i]!))
                note('déplacement sur une figurine', given[i]!.slice(0, 60))
              if (movement !== undefined && !/warp|place|swap|teleport|leap/i.test(given[i]!)) {
                const from = { ...acting, position: a.from }
                const ok = key(a.from) === k || reachable(board, from, movement).some((s) => key(s.at) === k)
                if (!ok && a.cost <= movement) note('déplacement impossible à pied', given[i]!.slice(0, 60))
              }
              at = a.to
            }
            if (a.kind === 'attack' && a.target && !a.spell) {
              stats.attacks++
              const target = board.figures.find((f) => f.id === a.target!.id)
              const from = { ...acting, position: at }
              if (target && opponentsOf(board, acting).includes(target)) {
                if (between(from, target) > a.range) note('cible hors de portée', given[i]!.slice(0, 60))
                else if (!sight(board, from, target).clear)
                  note('cible hors de la ligne de vue', given[i]!.slice(0, 60))
              }
            }
          }
        })
      }
    }

    const byKind = new Map<string, Finding[]>()
    for (const f of findings) byKind.set(f.kind, [...(byKind.get(f.kind) ?? []), f])
    const lines = [
      '# IA auto sur plateaux aléatoires (généré, non versionné)',
      '',
      `${all.length} cartes × ${BOARDS} plateaux = ${stats.turns} tours. Étapes passées seules (« Non ») : ${stats.alone}. ` +
        `Arrêts sur une étape vraie : ${stats.stoppedTrue} ; sur une étape que l’aide ne lit pas : ${stats.stoppedUnknown}. ` +
        `Étapes jouées : ${stats.played}. Déplacements contrôlés : ${stats.moves} ; attaques avec une cible : ${stats.attacks}.`,
      '',
      `**${findings.length} constats.**`,
      '',
    ]
    for (const [kind, list] of [...byKind].sort((a, b) => b[1].length - a[1].length)) {
      lines.push(`## ${kind} (${list.length})`, '', '| Carte | Fois | Graine | Détail |', '|---|---|---|---|')
      const perCard = new Map<string, Finding[]>()
      for (const f of list) perCard.set(f.card, [...(perCard.get(f.card) ?? []), f])
      for (const [c, fs] of [...perCard].sort((a, b) => b[1].length - a[1].length).slice(0, 25))
        lines.push(`| ${c} | ${fs.length} | ${fs[0]!.seed} | ${fs[0]!.detail.replace(/\|/g, '/')} |`)
      lines.push('')
    }
    mkdirSync(out, { recursive: true })
    writeFileSync(`${out}simulation.md`, lines.join('\n'))
    expect(all.length).toBeGreaterThan(0)
  }, 300_000)
})
