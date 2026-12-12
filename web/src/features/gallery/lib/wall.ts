/**
 * How many columns show `count` cards the largest in a screen of this shape (`screen`, `card`: width / height).
 */
export function wallColumns(count: number, screen: number, card: number): number {
  let best = { columns: 1, size: 0 }
  for (let columns = 1; columns <= count; columns++) {
    const rows = Math.ceil(count / columns)
    // The card's height, in screen heights: its cell's, or what the cell's width allows
    const size = Math.min(1 / rows, screen / columns / card)
    if (size > best.size + 1e-9) best = { columns, size }
  }
  return best.columns
}
