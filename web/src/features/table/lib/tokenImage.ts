import type { TokenPiece } from '../api/types'

/**
 * The picture a token shows: the one chosen for it on the map (a variant), else its colour's, else its
 * type's.
 */
export function tokenImage(token: { color?: string | null; image?: string | null }, piece: TokenPiece | undefined) {
  return token.image || (token.color && piece?.colors?.[token.color]) || piece?.image || undefined
}

/** Every picture a token type offers: its own, one per colour, then its variants (from every enabled pack). */
export function tokenImages(piece: TokenPiece | undefined): string[] {
  if (!piece) return []
  const colors = Object.values(piece.colors ?? {}).filter((image): image is string => !!image)
  return [...new Set([...(piece.image ? [piece.image] : []), ...colors, ...(piece.variants ?? [])])]
}

/**
 * The token a figure is drawn as while it has one of these effects (a Burrowed figure is replaced by the Burrow
 * token): its picture of that number when it prints one, else its own. None when no token stands for them.
 */
export function standInImage(
  tokens: Record<string, TokenPiece> | undefined,
  effects: unknown,
  number: number | undefined,
): string | undefined {
  if (!tokens || !Array.isArray(effects) || effects.length === 0) return undefined
  const piece = Object.values(tokens).find((p) => !!p.figureEffect && effects.includes(p.figureEffect))
  if (!piece) return undefined
  return (number !== undefined ? piece.numbered?.[number - 1] : undefined) || piece.image || undefined
}

/**
 * How far a token's picture is turned, in degrees: what the map says, else a quarter when its footprint lies the
 * other way round from its catalogue size (2×1 laid 1×2). A token of unknown size is pictured lying down.
 */
export function tokenAngle(
  rect: { w: number; h: number },
  piece: TokenPiece | undefined,
  rotation?: number | null,
): number {
  if (rotation !== undefined && rotation !== null) return ((rotation % 360) + 360) % 360
  if (rect.w === rect.h) return 0
  const size = /^(\d+)x(\d+)$/.exec(piece?.size ?? '')
  const upright = !!size && Number(size[2]) > Number(size[1])
  return rect.h > rect.w === upright ? 0 : 90
}

/** Whether a picture turned this far has its sides swapped in the footprint. */
export const isSideways = (angle: number) => angle % 180 === 90
