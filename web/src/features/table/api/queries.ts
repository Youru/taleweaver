import { registerTileSides } from '@/shared/lib/tiles'
import { useQuery } from '@tanstack/vue-query'
import { http } from '@/shared/api/http'
import type { BoardPieces } from './types'

export const boardKeys = {
  pieces: ['catalog', 'board'] as const,
}

/** Tiles, token types and figures of the enabled packs (they never change while the app runs). */
export function useBoardPieces() {
  return useQuery({
    queryKey: boardKeys.pieces,
    queryFn: async ({ signal }) => {
      const pieces = await http<BoardPieces>('/api/catalog/board', { signal })
      registerTileSides(pieces.tiles)
      return pieces
    },
    staleTime: Infinity,
  })
}
