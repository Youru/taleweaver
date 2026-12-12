import { keepPreviousData, useQuery } from '@tanstack/vue-query'
import { computed, toValue, type MaybeRefOrGetter } from 'vue'
import { http } from '@/shared/api/http'
import type { LocalizedText } from '@/shared/lib/localized'

/** The categories, in the order of the server. */
export const galleryCategories = [
  'enemies',
  'allies',
  'adventurers',
  'items',
  'upgrades',
  'disciplines',
  'initiative',
  'loot',
  'tiles',
  'tokens',
  'figures',
  'portraits',
  'dice',
  'art',
  'other',
  'icons',
  'templates',
] as const
export type GalleryCategory = (typeof galleryCategories)[number]

export interface GalleryPicture {
  image: string
  back?: string | null
  category: GalleryCategory
  name: LocalizedText
  detail?: string | null
  pack?: string | null
  /** A secret of the box; in a game, what the players have not seen yet. */
  hidden: boolean
  /** Degrees to turn it clockwise to read it. */
  rotation: number
}

/** Every picture of the assets: on the GM's computer only. */
export function useGallery(enabled: MaybeRefOrGetter<boolean> = true) {
  return useQuery({
    queryKey: ['gallery'] as const,
    queryFn: ({ signal }) => http<GalleryPicture[]>('/api/gallery', { signal }),
    staleTime: Infinity,
    enabled: computed(() => toValue(enabled)),
  })
}

/** What a game uses now; `version` changes with the game. */
export function useGamePictures(
  gameId: MaybeRefOrGetter<string>,
  version: MaybeRefOrGetter<string | number>,
  enabled: MaybeRefOrGetter<boolean>,
) {
  return useQuery({
    queryKey: computed(() => ['gallery', 'game', toValue(gameId), toValue(version)] as const),
    queryFn: ({ signal }) =>
      http<GalleryPicture[]>(`/api/games/${encodeURIComponent(toValue(gameId))}/pictures`, { signal }),
    enabled: computed(() => toValue(enabled)),
    placeholderData: keepPreviousData,
  })
}
