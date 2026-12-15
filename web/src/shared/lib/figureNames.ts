import { shallowRef } from 'vue'

/**
 * What the GM reads instead of the engine's ids: "bandit-chief-1" → "Chef bandit 1". The play page keeps it up to date
 * (games/lib/useFigureNames); the ids themselves stay what the logic compares.
 */
const names = shallowRef<ReadonlyMap<string, string>>(new Map())

/** The same, read without following it: those who add names must not run again when others do. */
let known: ReadonlyMap<string, string> = names.value

/** Added to those known: the journal still names the figures of the encounters before. */
export function nameFigures(more: Iterable<readonly [string, string]>) {
  const next = new Map(known)
  let changed = false
  for (const [id, name] of more) {
    if (!name || next.get(id) === name) continue
    next.set(id, name)
    changed = true
  }
  if (changed) {
    known = next
    names.value = next
  }
}

/** "cave-sickle-2" → "Cave sickle 2": an id nobody named, made readable. */
export const spelledOut = (id: string) => {
  const words = id.replaceAll('-', ' ')
  return words.charAt(0).toUpperCase() + words.slice(1)
}

/** One id alone, named or at least spelled out. */
export const figureLabel = (id: string) =>
  names.value.get(id) ?? (/^[a-z][a-z0-9]*(-[a-z0-9]+)+$/.test(id) ? spelledOut(id) : id)

/** A text with ids in it ("bandit-1 (3), bandit-2 (4)"): those known are named, the rest is left as it is. */
export const namedIn = (text: string) =>
  text.replace(/[a-z][a-z0-9]*(?:-[a-z0-9]+)+/g, (id) => names.value.get(id) ?? id)

/** Where the names of the families are kept: a figure or its card may have the same id, and another name. */
export const familyName = (id: string) => `family:${id}`

/**
 * A content id in words ("um1:item/cave-sickle" → "Cave Sickle"): named by useContentNames, else spelled out. What is not
 * an id (a name already, a number) stays as it is.
 */
export function contentLabel(id: string): string {
  const short = id.slice(id.lastIndexOf('/') + 1)
  return (
    names.value.get(id) ??
    names.value.get(short) ??
    names.value.get(familyName(short)) ??
    (/^[a-z][a-z0-9]*(-[a-z0-9]+)*$/.test(short) ? spelledOut(short) : short)
  )
}

/** Where the names of the token types are kept: a board token's key only holds the end of its type. */
export const tokenName = (type: string) => `token:${type.slice(type.lastIndexOf('/') + 1)}`

/** A board token's key in words: "totem:blue" → "Totem bleu". <paramref name="translate"/> is vue-i18n's t. */
export function tokenLabel(
  key: string,
  translate: (key: string, args: Record<string, string>) => string,
  hasMessage: (key: string) => boolean,
): string {
  const [kind = key, color] = key.slice(key.lastIndexOf('/') + 1).split(':')
  const name = names.value.get(tokenName(kind)) ?? spelledOut(kind)
  if (!color) return name
  // The colour agrees with the noun where the language asks for it ("Sortie bleue")
  const word = [`workshop.map.colorOf.${kind}.${color}`, `workshop.map.color.${color}`].find(hasMessage)
  return translate('workshop.print.tokenLabel', { name, color: word ? translate(word, {}) : color })
}
