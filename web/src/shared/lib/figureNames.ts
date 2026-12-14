import { shallowRef } from 'vue'

/**
 * What the GM reads instead of the engine's ids: "bandit-chief-1" → "Chef bandit 1". The play page keeps it up to date
 * (games/lib/useFigureNames); the ids themselves stay what the logic compares.
 */
const names = shallowRef<ReadonlyMap<string, string>>(new Map())

/** Added to those known: the journal still names the figures of the encounters before. */
export function nameFigures(more: Iterable<readonly [string, string]>) {
  const next = new Map(names.value)
  let changed = false
  for (const [id, name] of more) {
    if (!name || next.get(id) === name) continue
    next.set(id, name)
    changed = true
  }
  if (changed) names.value = next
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
