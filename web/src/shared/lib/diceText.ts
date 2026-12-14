/** Die colours as the books print them in capitals ("roll the BLACK die", "un VIOLET de Dégâts"). */
const colours: Record<string, string> = {
  BLACK: 'black',
  NOIR: 'black',
  NOIRE: 'black',
  NOIRS: 'black',
  PURPLE: 'purple',
  VIOLET: 'purple',
  VIOLETS: 'purple',
  ORANGE: 'orange',
  ORANGES: 'orange',
  RED: 'red',
  ROUGE: 'red',
  ROUGES: 'red',
  GREEN: 'green',
  VERT: 'green',
  VERTS: 'green',
  BLUE: 'blue',
  BLEU: 'blue',
  BLEUS: 'blue',
  WHITE: 'white',
  BLANC: 'white',
  BLANCS: 'white',
  GREY: 'grey',
  GRAY: 'grey',
  GRIS: 'grey',
  TEAL: 'teal',
  // The Pit Boss: named only before "die" ("a FIRE die"), "ON FIRE" being a title
  FIRE: 'fire',
  FEU: 'fire',
  SKY: 'sky',
  CIEL: 'sky',
}

const named = new Set(['fire', 'sky'])

/** An icon the cards print in their text, kept in the data as a tag: "[star] +2", "a [Melee] ATK". */
export type TextIcon =
  'shield' | 'book' | 'star' | 'skull' | 'defense' | 'armor' | 'movement' | 'melee' | 'ranged' | 'meleeRanged'

/**
 * A piece of text; a die named in it (the word is kept: it follows its icon; a "[die:red]" has none); or an icon,
 * with the number printed on it.
 */
export type DicePiece = { text: string } | { text: string; die: string } | { text: string; icon: TextIcon }

const word = /\b[A-Z]{3,}\b/g

/**
 * Splits a text on the dice it names. A colour after another capitalised word is a token's
 * colour ("OBJECTIF BLEU", "BLUE LOOT"), not a die.
 */
export function diceText(text: string): DicePiece[] {
  const pieces: DicePiece[] = []
  let last = 0
  for (const m of text.matchAll(tag)) {
    const between = text.slice(last, m.index)
    last = m.index + m[0].length
    pieces.push(...diceWords(between))
    const die = m[1]?.toLowerCase()
    if (die) {
      // "PURPLE [die:purple]": the word already has its icon
      const named = pieces.at(-1)?.text.trim() ? pieces.at(-1) : pieces.at(-2)
      if (!(named?.text && 'die' in named && named.die === die)) pieces.push({ text: '', die })
    } else {
      const icon = m[2]!.toLowerCase()
      pieces.push({ text: m[3] ?? '', icon: icon === 'melee or ranged' ? 'meleeRanged' : (icon as TextIcon) })
    }
  }
  pieces.push(...diceWords(text.slice(last)))
  return pieces
}

const tag =
  /\[(?:die:([a-z-]+)|(melee or ranged|melee|ranged|shield|book|star|skull|defense|armor|movement)(?: (\d))?)\]/gi

function diceWords(text: string): DicePiece[] {
  const pieces: DicePiece[] = []
  let last = 0
  for (const m of text.matchAll(word)) {
    const die = colours[m[0]]
    if (!die) continue
    const before = text.slice(0, m.index).trimEnd()
    const after = text.slice(m.index + m[0].length).trimStart()
    if (/\b[A-Z]{3,}$/.test(before) && !colours[/([A-Z]+)$/.exec(before)![1]!]) continue
    if (/^(EXIT|LOOT|OBJECTIVE|TOKEN|SORTIE|BUTIN|OBJECTIF|JETON)\b/.test(after)) continue
    if (named.has(die) && !/^(die|dice|d[ée]s?|of)\b/i.test(after)) continue
    if (m.index > last) pieces.push({ text: text.slice(last, m.index) })
    pieces.push({ text: m[0], die })
    last = m.index + m[0].length
  }
  if (last < text.length) pieces.push({ text: text.slice(last) })
  return pieces
}
