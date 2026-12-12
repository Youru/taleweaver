import { describe, expect, it } from 'vitest'
import type { GalleryPicture } from '../api/gallery'
import { filterGallery, type GalleryFilter } from './filter'
import { wallColumns } from './wall'

const picture = (image: string, more: Partial<GalleryPicture> = {}): GalleryPicture => ({
  image,
  category: 'items',
  name: { en: image },
  hidden: false,
  rotation: 0,
  ...more,
})
const all: GalleryFilter = { category: null, pack: null, search: '', hidden: false }

describe('the gallery filter', () => {
  const pictures = [
    picture('sword', { name: { en: 'Sword', fr: 'Épée' }, pack: 'a' }),
    picture('boss', { category: 'enemies', hidden: true, pack: 'b' }),
    picture('wolf', { category: 'enemies', detail: 'rare', pack: 'b' }),
    picture('frame', { category: 'templates' }),
  ]
  const names = (filter: Partial<GalleryFilter>) =>
    filterGallery(pictures, { ...all, ...filter }).shown.map((p) => p.image)

  it('keeps the hidden pictures away until asked, and says how many', () => {
    expect(names({})).toEqual(['sword', 'wolf'])
    expect(filterGallery(pictures, all).masked).toBe(1)
    expect(names({ hidden: true })).toEqual(['sword', 'boss', 'wolf'])
  })

  it('counts the open pictures of each category', () => {
    expect(filterGallery(pictures, all).categories).toEqual([
      { category: 'enemies', count: 1 },
      { category: 'items', count: 1 },
      { category: 'templates', count: 1 },
    ])
  })

  it('filters by box and searches any language, without accents, and the detail', () => {
    expect(names({ pack: 'b' })).toEqual(['wolf'])
    expect(names({ search: 'epee' })).toEqual(['sword'])
    expect(names({ search: 'rare wolf' })).toEqual(['wolf'])
  })

  it('shows the app’s own material only by its category', () => {
    expect(names({ search: 'frame' })).toEqual([])
    expect(names({ category: 'templates' })).toEqual(['frame'])
  })
})

describe('the wall of cards', () => {
  it.each([
    [1, 1],
    [2, 2],
    [4, 2],
    [6, 3],
  ])('%i combatant cards on a 16:9 screen: %i columns', (count, columns) => {
    expect(wallColumns(count, 16 / 9, 6 / 5)).toBe(columns)
  })

  it('stacks them on an upright screen', () => {
    expect(wallColumns(2, 9 / 16, 6 / 5)).toBe(1)
  })
})
