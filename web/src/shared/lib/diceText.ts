/** Die colours as the books print them in capitals ("roll the BLACK die", "un VIOLET de Dégâts"). */
const colours: Record<string, string> = {
  BLACK: 'black', NOIR: 'black', NOIRE: 'black', NOIRS: 'black',
  PURPLE: 'purple', VIOLET: 'purple', VIOLETS: 'purple',
  ORANGE: 'orange', ORANGES: 'orange',
  RED: 'red', ROUGE: 'red', ROUGES: 'red',
  GREEN: 'green', VERT: 'green', VERTS: 'green',
  BLUE: 'blue', BLEU: 'blue', BLEUS: 'blue',
  WHITE: 'white', BLANC: 'white', BLANCS: 'white',
  GREY: 'grey', GRAY: 'grey', GRIS: 'grey',
  TEAL: 'teal',
  // The Pit Boss: named only before "die" ("a FIRE die"), "ON FIRE" being a title
  FIRE: 'fire', FEU: 'fire', SKY: 'sky', CIEL: 'sky',
}

const named = new Set(['fire', 'sky'])

/** A piece of text, or a die named in it (the word is kept: it follows its icon). */
export type DicePiece = { text: string } | { text: string; die: string }

const word = /\b[A-Z]{3,}\b/g

/**
 * Splits a text on the dice it names. A colour after another capitalised word is a token's
 * colour ("OBJECTIF BLEU", "BLUE LOOT"), not a die.
 */
export function diceText(text: string): DicePiece[] {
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
