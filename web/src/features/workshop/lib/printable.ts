import { tokenImage, type BoardPieces } from '@/features/table'
import { pick, type Language, type LocalizedText } from '@/shared/lib/localized'
import type { DraftAction, DraftNode, DraftScenario } from '../api/types'
import { printedAchievements } from './achievements'
import { eventsOf, eventsOfToken, tokenRulesOf } from './events'
import { captionOf } from './graph'
import { printBlocks, type PrintBlock } from './printChecks'
import { mapOf, setupOf, tokenKey, type DraftMap, type DraftSetup } from './map'

/**
 * What the printed page of an encounter shows, laid out as the official Encounter template: the
 * name and introduction, the map, the setup list, the end conditions with their rewards, the special
 * rules, and the hidden text of each token (read through the red filter).
 */
export interface EncounterSheet {
  id: string
  name: string
  intro: string
  location?: string
  /** The encounter's loot level ("mundane"…), printed under the north arrow and beside the Loot title. */
  lootLevel?: string
  northArrow: number
  setup: SetupLine[]
  ends: PrintedEnd[]
  /** A rule's text in the clear; its branches (PASS:, FAIL:…) hidden in their own boxes, as in the books. */
  rules: { name: string; text: string; branches?: HiddenBlock[] }[]
  /** Curiously Hidden Rules: read only when an event says so (printed under the red filter, their marks 1:, A:, PASS: in the clear). */
  hiddenRules: { name: string; text: string; blocks: HiddenBlock[] }[]
  achievements?: { name: string; condition: string; hiddenText: string }[]
  hidden: HiddenSection[]
}

export interface SetupLine {
  /** tiles, terrain, totem, objective, loot, exit, encounter, combatant, figures */
  group: string
  items: string[]
}

export interface PrintedEnd {
  kind: 'win' | 'lose'
  /** A win condition after the first one: "Alternate win condition". */
  alternate?: boolean
  text: string
  reward: string
  /** Where it leads: a step's caption, or an ending ("@victory"…). */
  next?: string
  /** The checks after the reward ("Flag Check: …? YES: Continue to …"): they say where it leads instead. */
  checks?: PrintBlock[]
  /** Only in play once an event adds it: printed under the red filter. */
  later?: boolean
  /** Added later, but printed in the clear by the book. */
  visible?: boolean
}

export interface HiddenSection {
  /** The token category: loot, totem, objective, exit… */
  group: string
  entries: HiddenEntry[]
}

export interface HiddenEntry {
  key: string
  /** The token's colour, or its name when it has none. */
  label: string
  /** The token's picture (asset path), printed before the label as in the books. */
  image?: string
  /** How it is activated: printed in the clear. */
  activation: string
  /** What it reveals: printed under the red filter. */
  text: HiddenBlock[]
}

/** One box of hidden text: its branch ("A:", "PASS:", "RÉUSSITE :", "MASTERFUL PASS:"…) printed in the clear, then the text. */
export interface HiddenBlock {
  label?: string
  text: string
}

/** The order of the setup list and of the hidden sections, as in the books. */
const GROUPS = ['terrain', 'totem', 'objective', 'loot', 'exit', 'encounter', 'combatant', 'direction']

const counted = (labels: string[]) => {
  const counts = new Map<string, number>()
  for (const label of labels) counts.set(label, (counts.get(label) ?? 0) + 1)
  return [...counts].map(([label, n]) => `${n} × ${label}`)
}

export function encounterSheet(
  scenario: DraftScenario,
  node: DraftNode,
  pieces: BoardPieces | undefined,
  language: Language,
  colorName: (color: string) => string,
  /** "Blue Loot" or "Loot bleu": the order of the language. */
  tokenLabel: (name: string, color: string) => string = (name, color) => `${color} ${name}`,
  /** What starts an event in words ("Enemy defeated"), for the hidden texts tied to no token. */
  triggerName: (on: string) => string = (on) => on,
  /** How a step an end condition leads to is named (a chapter booklet names the chapter of a step outside it). */
  stepCaption: (step: DraftNode) => string = (step) => captionOf(step, language),
): EncounterSheet {
  const text = (value: LocalizedText | undefined) => pick(value, language)
  const map = mapOf(node)
  const setup = setupOf(node)
  const categoryOf = (type: string) => pieces?.tokens[type]?.category ?? 'encounter'
  const tokenName = (type: string) => text(pieces?.tokens[type]?.name) || type.split('/').pop() || type

  const lines = setupLines(map, setup, pieces, language, colorName)

  const caption = (target: string | undefined) => {
    if (!target) return undefined
    const step = scenario.nodes.find((n) => n.id === target)
    return step ? stepCaption(step) : target
  }
  let wins = 0
  const ends = (node.endConditions ?? []).map((e) => {
    // The reward's own actions (XP, Restore…) are in its text; only its checks are printed
    const checks = printBlocks(e.mechanics as DraftAction[] | undefined, language, () => undefined, (id) => caption(id)!)
      .filter((b) => b.kind !== 'text')
    return {
      kind: e.kind === 'lose' ? ('lose' as const) : ('win' as const),
      ...(e.kind !== 'lose' && wins++ > 0 ? { alternate: true } : {}),
      text: text(e.text),
      reward: text(e.reward),
      ...(checks.length ? { checks } : { next: caption(e.next) }),
      ...(e.active === false ? { later: true } : {}),
      ...(e.active === false && e.visible === true ? { visible: true } : {}),
    }
  })

  const rules = (node.specialRules ?? []).map((r) => {
    const blocks = hiddenBlocks([text(r.text)])
    const branches = blocks.filter((b) => b.label)
    return branches.length
      ? { name: text(r.name), text: blocks.filter((b) => !b.label).map((b) => b.text).join('\n'), branches }
      : { name: text(r.name), text: text(r.text) }
  })
  // The texts a rule already prints: a token or an event that repeats them prints nothing more
  const printed = [...(node.specialRules ?? []), ...((node.hiddenRules as { text?: LocalizedText }[]) ?? [])].map((r) =>
    squash(text(r.text)),
  )
  const unprinted = (blocks: HiddenBlock[]) => blocks.filter((b) => !printed.some((rule) => rule.includes(squash(b.text))))

  // Every token with something to read: those of the map, and those described without being on it
  const keys = [...new Set([...map.tokens.map((t) => tokenKey(t.type, t.color)), ...Object.keys(tokenRulesOf(node))])]
  // A token described without being on the map ("loot:yellow") takes the type of its category
  const typeOfKey = (key: string) =>
    map.tokens.find((t) => tokenKey(t.type, t.color) === key)?.type ??
    Object.keys(pieces?.tokens ?? {}).find((type) => type.split('/').pop() === key.split(':')[0])
  const sections = new Map<string, HiddenEntry[]>()
  for (const key of keys) {
    const rule = tokenRulesOf(node)[key]
    const hiddenText = unprinted(hiddenBlocks(eventsOfToken(node, key).flatMap((e) => eventTexts(e, language)), true))
    const activation = text(rule?.activation)
    // A token with nothing hidden (an exit: its condition is a win condition) is not listed, as in the books,
    // unless the book describes it in the clear (a locked door)
    if (!hiddenText.length && !(rule?.listed && activation)) continue
    const type = typeOfKey(key)
    const [short, color] = key.split(':')
    const group = type ? categoryOf(type) : (short ?? 'encounter')
    const label = color
      ? tokenLabel(type ? tokenName(type) : (short ?? key), colorName(color))
      : type
        ? tokenName(type)
        : key
    const piece = type ? pieces?.tokens[type] : undefined
    // The picture of the token laid on the map (a variant may have been chosen), else of its type
    const laid = map.tokens.find((t) => tokenKey(t.type, t.color) === key)
    const image = tokenImage(laid ?? { color }, piece)
    // Tokens of one kind told apart by colour only for the app (six Revelers) but with the same text: printed once, as in the books
    const entries = sections.get(group) ?? []
    const same = squash(hiddenText.map((b) => b.text).join(' '))
    const twin = entries.findIndex((o) => o.key.split(':')[0] === short && squash(o.text.map((b) => b.text).join(' ')) === same)
    if (twin >= 0) {
      const name = type ? tokenName(type) : (short ?? key)
      const first = { ...entries[twin]!, label: capitalize(name) }
      delete first.image
      entries[twin] = first
      continue
    }
    sections.set(group, [
      ...entries,
      { key, label: capitalize(label), ...(image ? { image } : {}), activation, text: hiddenText },
    ])
  }
  // The texts of the events tied to no token (an enemy falls, a round starts, an area is revealed…):
  // printed too, unless a rule already prints them (Sickle Rush) or another event the same text
  const linked = new Set(Object.values(tokenRulesOf(node)).flatMap((r) => r.events ?? []))
  const untied: HiddenEntry[] = []
  for (const event of eventsOf(node)) {
    if (linked.has(event.id) || event.trigger.on === 'tokenActivated') continue
    const blocks = unprinted(hiddenBlocks(eventTexts(event, language), true))
    if (!blocks.length) continue
    const same = squash(blocks.map((b) => b.text).join(' '))
    if (untied.some((o) => squash(o.text.map((b) => b.text).join(' ')) === same)) continue
    printed.push(...blocks.map((b) => squash(b.text)))
    const trigger = event.trigger as { on: string; family?: string; round?: number; area?: string }
    const family = trigger.family ? text(pieces?.families[trigger.family]?.name) || trigger.family : undefined
    const detail = family ?? trigger.round ?? trigger.area
    untied.push({
      key: event.id,
      label: detail !== undefined ? `${triggerName(trigger.on)} : ${detail}` : triggerName(trigger.on),
      activation: '',
      text: blocks,
    })
  }
  if (untied.length) sections.set('event', untied)

  const hidden = [...sections]
    .sort(([a], [b]) => rank(a) - rank(b))
    .map(([group, entries]) => ({
      group,
      entries: [...entries].sort((a, b) => colorRank(a.key.split(':')[1]) - colorRank(b.key.split(':')[1])),
    }))

  return {
    id: node.id,
    name: text(node.name) || node.id,
    intro: text(node.intro),
    location: node.locationType,
    lootLevel: node.lootLevel,
    northArrow: Number((node.map as { northArrow?: number } | undefined)?.northArrow ?? 0),
    setup: lines,
    ends,
    rules,
    achievements: printedAchievements(node, language),
    hiddenRules: ((node.hiddenRules as { name?: LocalizedText; text?: LocalizedText }[] | undefined) ?? []).map(
      (r) => ({ name: text(r.name), text: text(r.text), blocks: hiddenBlocks([text(r.text)], true) }),
    ),
    hidden,
  }
}

const rank = (group: string) => {
  const i = ['loot', 'totem', 'objective', 'exit', 'direction', 'encounter', 'combatant'].indexOf(group)
  return i < 0 ? 99 : i
}

/** The order of the colours in the books: blue, red, green, yellow, orange, purple… (stable otherwise). */
const COLORS = ['blue', 'red', 'green', 'yellow', 'orange', 'purple', 'pink', 'white', 'indigo']
const colorRank = (color: string | undefined) => {
  const i = color ? COLORS.indexOf(color) : -1
  return i < 0 ? COLORS.length : i
}

/** A text reduced to its letters and digits, to find it inside another. */
const squash = (value: string) => value.toLowerCase().replace(/[^a-z0-9]/g, '')

/** "UM5" before "UM31": the numbers compared as numbers. */
const byNumber = (a: string, b: string) => a.localeCompare(b, undefined, { numeric: true })

/**
 * The Setup box: the tiles, then each kind of token counted ("2 × Blue"), the terrain by size, and
 * the figures. For an encounter's board, or for one of its diagrams (only what the diagram lays).
 */
export function setupLines(
  map: DraftMap,
  setup: DraftSetup,
  pieces: BoardPieces | undefined,
  language: Language,
  colorName: (color: string) => string,
): SetupLine[] {
  const text = (value: LocalizedText | undefined) => pick(value, language)
  const categoryOf = (type: string) => pieces?.tokens[type]?.category ?? 'encounter'
  const tokenName = (type: string) => text(pieces?.tokens[type]?.name) || type.split('/').pop() || type
  const lines: SetupLine[] = []
  if (map.tiles.length) {
    // In number order, as the books list them: UM31, UM33, UM35…
    const names = [...new Set(map.tiles.map((t) => pieces?.tiles[t.ref]?.name ?? t.ref))]
    lines.push({ group: 'tiles', items: [names.sort(byNumber).join(', ')] })
  }
  for (const group of GROUPS) {
    const tokens = map.tokens.filter((t) => categoryOf(t.type) === group)
    if (!tokens.length) continue
    if (group === 'terrain') {
      lines.push({ group, items: terrainItems(tokens.map((t) => t.type)) })
      continue
    }
    lines.push({
      group,
      items: counted(
        [...tokens]
          .sort((a, b) => colorRank(a.color) - colorRank(b.color))
          .map((t) => (t.color ? capitalize(colorName(t.color)) : tokenName(t.type))),
      ),
    })
  }
  /**
   * Terrain as the books write it: "7 x Obstructing (2x1)", the size from the catalogue rather than
   * from the token's name; each kind together, the largest first, kinds in the order of the map.
   */
  function terrainItems(types: string[]): string[] {
    const kinds: string[] = []
    const entries = new Map<string, { kind: string; size: string; area: number; n: number }>()
    for (const type of types) {
      const kind = terrainName(tokenName(type))
      const size = pieces?.tokens[type]?.size ?? '1x1'
      const [w = 1, h = 1] = size.split('x').map(Number)
      if (!kinds.includes(kind)) kinds.push(kind)
      const key = `${kind} (${size})`
      const entry = entries.get(key) ?? { kind, size, area: w * h, n: 0 }
      entry.n++
      entries.set(key, entry)
    }
    return [...entries.values()]
      .sort((a, b) => kinds.indexOf(a.kind) - kinds.indexOf(b.kind) || b.area - a.area)
      .map((e) => `${e.n} × ${e.kind} (${e.size})`)
  }
  const others = map.tokens.filter((t) => !GROUPS.includes(categoryOf(t.type)))
  if (others.length) lines.push({ group: 'other', items: counted(others.map((t) => tokenName(t.type))) })
  /** A card named by its ref ("um1:combatant/blighted-terror-common") belongs to the longest family it starts with. */
  const familyOf = (ref: string | undefined) => {
    const card = ref?.split('/').pop() ?? ''
    return Object.keys(pieces?.families ?? {})
      .filter((f) => card.startsWith(f))
      .sort((a, b) => b.length - a.length)[0]
  }
  const families = setup.combatants.map((c) => {
    const family = c.family ?? familyOf(c.ref)
    const name = text(family ? pieces?.families[family]?.name : undefined) || family || c.ref || '?'
    const mention = text(c.mention)
    return mention ? `${name} (${mention})` : name
  })
  if (families.length) lines.push({ group: 'figures', items: counted(families) })
  return lines
}

/**
 * A terrain token's name without its size ("Obstructing 1X2" → "Obstructing") nor the words the
 * books leave out ("Terrain Light Water" → "Water").
 */
export function terrainName(name: string): string {
  const bare = name
    .replace(/\s+\d+\s*[xX]\s*\d+$/, '')
    .replace(/^Terrain\s+/, '')
    .trim()
  return bare === 'Light Water' ? 'Water' : bare
}

/** A setup group printed in a column; `continued` when it began in the previous one. */
export interface SetupCell {
  group: string
  continued: boolean
  items: string[]
}

/**
 * The setup groups over `count` columns, as balanced as the books: whole groups when that is not
 * much taller (Totems | Objectives | Loot); otherwise a group too long goes on in the next column
 * ("Terrain (continued)"), and never starts with fewer than two of its lines. Heights are reckoned in
 * lines: a heading, then each item by its length.
 */
export function setupColumns(lines: SetupLine[], count = 3, lineLength = 28): SetupCell[][] {
  const HEADING = 1.3
  const weight = (item: string) => Math.max(1, Math.ceil(item.length / lineLength))
  const pack = (height: number, split: boolean): SetupCell[][] | undefined => {
    const columns: SetupCell[][] = [[]]
    let used = 0
    const next = () => {
      columns.push([])
      used = 0
    }
    for (const line of lines) {
      // A new group in this column needs its heading and two lines (or its only one)
      const opening = HEADING + line.items.slice(0, split ? 2 : undefined).reduce((sum, i) => sum + weight(i), 0)
      if (used > 0 && used + opening > height) next()
      let cell: SetupCell = { group: line.group, continued: false, items: [] }
      columns.at(-1)!.push(cell)
      used += HEADING
      for (const item of line.items) {
        if (split && cell.items.length > 0 && used + weight(item) > height) {
          next()
          cell = { group: line.group, continued: true, items: [] }
          columns.at(-1)!.push(cell)
          used += HEADING
        }
        cell.items.push(item)
        used += weight(item)
        // Whole groups: one taller than the column does not fit it
        if (!split && used > height + 1e-9) return undefined
      }
    }
    return columns.length <= count ? columns : undefined
  }
  const total = lines.reduce((sum, l) => sum + HEADING + l.items.reduce((s, i) => s + weight(i), 0), 0)
  const lowest = (split: boolean) => {
    for (let height = Math.max(1, total / count); height <= total + HEADING; height += 0.1) {
      const columns = pack(height, split)
      if (columns) return { height, columns }
    }
    return undefined
  }
  const whole = lowest(false)
  const cut = lowest(true)
  if (whole && (!cut || whole.height <= cut.height * 1.5)) return whole.columns
  return cut?.columns ?? [lines.map((l) => ({ group: l.group, continued: false, items: l.items }))]
}

const capitalize = (value: string) => value.charAt(0).toUpperCase() + value.slice(1)

/**
 * The steps of the scenario in reading order: the start first, then the order of the file, which is
 * the author's (the official books do not follow the exits: The Cave Sickle Queen prints the
 * alternate path, Sickle Spelunking, before Damp Depths).
 */
export function readingOrder(scenario: DraftScenario, chapter?: string): DraftNode[] {
  // A chapter's booklet: its steps only, in the order of its folder (the start first if it is there)
  const nodes = chapter ? scenario.nodes.filter((n) => n.chapter === chapter) : scenario.nodes
  const start = nodes.find((n) => n.id === scenario.start)
  return start ? [start, ...nodes.filter((n) => n !== start)] : [...nodes]
}

/** Setup groups printed beside the first half of a large map; the others go beside the second half. */
export const FIRST_HALF_GROUPS = ['tiles', 'terrain']

/**
 * The frame the books draw round a terrain token, by its kind (The Cave Sickle Queen): dark red for
 * Obstructing, grey for Dangerous, amber for Bug Creep, blue for water, light blue for a waterfall.
 * Undefined: no frame (the token's own picture is enough).
 */
export function terrainFrame(type: string): string | undefined {
  const kind = type.slice(type.lastIndexOf('/') + 1)
  const frames: [RegExp, string][] = [
    // A Passage is walked through: the books frame it in white, not in the red of Obstructing Terrain
    [/passage/, '#f2f2f2'],
    [/^obstructing/, '#9b1c1c'],
    [/^dangerous/, '#b9b9b9'],
    [/^bug-creep/, '#f0a43a'],
    [/^waterfall/, '#a9c6d6'],
    [/^water-.*dark|^water-dark/, '#1f5f9a'],
    [/^water/, '#2fa4dc'],
    [/^hindering/, '#5f9e3a'],
    [/^muck/, '#8a6a3a'],
    [/^cave-entrance/, '#d9d2c3'],
  ]
  return frames.find(([pattern]) => pattern.test(kind))?.[1]
}

/** The ring the books draw round a coloured token (totem, loot, objective…), in its colour. */
export const TOKEN_COLORS: Record<string, string> = {
  blue: '#29a3dc',
  red: '#c8202f',
  green: '#a6c83c',
  yellow: '#f2c21b',
  orange: '#ef8a1c',
  purple: '#7a4aa8',
  pink: '#e8579b',
  white: '#f2f2f2',
  indigo: '#3f4aa8',
  brown: '#7a4a24',
}

type TextEvent = { hiddenText?: LocalizedText; actions?: unknown }
type TextAction = {
  do?: string
  text?: LocalizedText
  actions?: TextAction[]
  options?: TextAction[]
  pass?: TextAction[]
  masterful?: TextAction[]
  fail?: TextAction[]
  fallback?: TextAction[]
  then?: TextAction[]
  else?: TextAction[]
}

/**
 * Every text an event shows, in reading order: its hidden text, then the texts of its actions, down
 * every branch (a choice's options, a check's pass, masterful pass and fail), as the books print them.
 */
export function eventTexts(event: TextEvent, language: Language): string[] {
  const texts: string[] = []
  const first = pick(event.hiddenText, language)
  if (first) texts.push(first)
  const walk = (actions: unknown) => {
    for (const action of (Array.isArray(actions) ? actions : []) as TextAction[]) {
      if (action.do === 'showText') {
        const shown = pick(action.text, language)
        if (shown) texts.push(shown)
      }
      walk(action.actions)
      walk(action.options)
      walk(action.pass)
      walk(action.masterful)
      walk(action.fail)
      walk(action.fallback)
      walk(action.then)
      walk(action.else)
    }
  }
  walk(event.actions)
  return texts
}

/** A branch's mark at the start of a sentence or a line: "A:", "1:" (a table of results), "PASS:", "RÉUSSITE :", "YES:", "MASTERFUL PASS:", "PASS WITH A RESULT OF 14 OR LESS:"… */
const BRANCH =
  /(?<=^|\n|[.!?"”):]\s+)((?:[A-E]|\d{1,2}|PASS|FAIL|YES|NO|OUI|NON|MASTERFUL PASS|PASS WITH A RESULT OF \d+\+?(?: OR (?:LESS|MORE))?|RÉUSSITE(?: MAGISTRALE| AVEC UN RÉSULTAT DE \d+\+?(?: OU (?:MOINS|PLUS))?)?|ÉCHEC)[   ]?:)\s+/g

/** A choice's option at the start of a line, printed in the clear in the books ("Try to use Diplomacy:", "DO NOTHING:"). */
const OPTION = /(?<=^|\n)([A-ZÀ-Ý][^.:!?\n]{1,48}?[   ]?:)[ \t]+(?=\S)/g

/**
 * The texts cut at each branch mark, so that each branch gets its own box, as in the books; with
 * `options`, at each choice's option too. A block the texts already said (a branch repeated by an
 * action after the event's text) is printed once.
 */
/** A line that sends the reader past the branches ("Continue reading below (after the Skill Check)."). */
const READ_ON =
  /continue reading (below|\(after)|(poursuivez|continuez) la lecture (ci-dessous|\(après)|reading the section after/i

export function hiddenBlocks(texts: string[], options = false): HiddenBlock[] {
  const blocks: HiddenBlock[] = []
  const said: string[] = []
  const push = (block: HiddenBlock) => {
    const key = squash(block.text)
    if (!key || said.some((s) => s.includes(key))) return
    said.push(key)
    blocks.push(block)
  }
  for (const text of texts) {
    const found = [...text.matchAll(BRANCH), ...(options ? [...text.matchAll(OPTION)] : [])]
      .sort((a, b) => a.index! - b.index!)
      .filter((m, i, all) => i === 0 || m.index! >= all[i - 1]!.index! + all[i - 1]![0].length)
    const head = text.slice(0, found[0]?.index ?? text.length).trim()
    if (head) push({ text: head })
    found.forEach((mark, i) => {
      const end = found[i + 1]?.index ?? text.length
      const body = text.slice(mark.index! + mark[0].length, end).trim()
      // A branch that sends the reader on ("Continue reading below") ends there: what follows is read by all
      const lines = body.split('\n')
      const stop = lines.findIndex((line) => READ_ON.test(line))
      if (stop < 0 || stop === lines.length - 1) return push({ label: mark[1]!, text: body })
      push({ label: mark[1]!, text: lines.slice(0, stop + 1).join('\n') })
      push({ text: lines.slice(stop + 1).join('\n').trim() })
    })
  }
  return blocks
}
