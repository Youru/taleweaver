import { galleryCategories, type GalleryCategory, type GalleryPicture } from '../api/gallery'

export interface GalleryFilter {
  category: GalleryCategory | null
  pack: string | null
  search: string
  /** The hidden ones too. */
  hidden: boolean
}

/** The app's own material, not the game's: only when asked for by its category. */
const technical: GalleryCategory[] = ['icons', 'templates']

const plain = (text: string) =>
  text
    .normalize('NFD')
    .replace(/\p{Diacritic}/gu, '')
    .toLowerCase()

/** Every word typed must be in the name (any language) or in the detail. */
function matches(picture: GalleryPicture, search: string) {
  const text = plain([...Object.values(picture.name), picture.detail ?? ''].join(' '))
  return plain(search)
    .split(/\s+/)
    .every((word) => text.includes(word))
}

/** The pictures shown, the categories to offer with their count, and how many the hidden toggle keeps away. */
export function filterGallery(pictures: GalleryPicture[], filter: GalleryFilter) {
  const inPack = pictures.filter((p) => (!filter.pack || p.pack === filter.pack) && matches(p, filter.search))
  const open = inPack.filter((p) => filter.hidden || !p.hidden)
  const inCategory = (p: GalleryPicture) =>
    filter.category ? p.category === filter.category : !technical.includes(p.category)
  return {
    shown: open.filter(inCategory),
    masked: inPack.filter((p) => !filter.hidden && p.hidden && inCategory(p)).length,
    categories: galleryCategories
      .map((category) => ({ category, count: open.filter((p) => p.category === category).length }))
      // The one chosen stays, even empty: else it could not be left
      .filter((c) => c.count > 0 || c.category === filter.category),
    total: open.filter((p) => !technical.includes(p.category)).length,
  }
}
