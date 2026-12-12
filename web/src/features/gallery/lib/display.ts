import { computed, ref } from 'vue'
import { maxDisplayed, useShowToPlayers, type DisplayedPicture } from '@/shared/lib/showToPlayers'

/** What stays on the players' screens, changed picture by picture (the server takes the whole list). */
export function useDisplay() {
  const sharing = useShowToPlayers()
  const error = ref<string>()
  const pictures = computed(() => sharing?.value?.display ?? [])
  const has = (image: string) => pictures.value.some((p) => p.image === image)

  async function set(next: DisplayedPicture[]) {
    error.value = undefined
    try {
      await sharing?.value?.setDisplay(next)
    } catch (e) {
      error.value = (e as Error).message
    }
  }
  return {
    pictures,
    error,
    has,
    set,
    full: computed(() => pictures.value.length >= maxDisplayed),
    toggle: (picture: DisplayedPicture) =>
      set(
        has(picture.image)
          ? pictures.value.filter((p) => p.image !== picture.image)
          : [...pictures.value, picture].slice(0, maxDisplayed),
      ),
  }
}
