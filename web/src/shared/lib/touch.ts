import { onBeforeUnmount, ref } from 'vue'

/** A screen used with a finger (a tablet): larger buttons, nothing that needs a keyboard. */
export function useTouch() {
  const query = typeof window.matchMedia === 'function' ? window.matchMedia('(pointer: coarse)') : undefined
  const touch = ref(!!query?.matches)
  const update = () => (touch.value = !!query?.matches)
  query?.addEventListener?.('change', update)
  onBeforeUnmount(() => query?.removeEventListener?.('change', update))
  return touch
}
