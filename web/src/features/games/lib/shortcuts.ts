import { onBeforeUnmount, onMounted } from 'vue'

/**
 * The GM's keyboard, on the computer: a key clicks the button that carries it (data-shortcut), so that it does what a
 * tap does and nothing when that button is absent or off. On a tablet the same buttons are large (ThumbBar).
 */
const keys: Record<string, string> = {
  o: 'yes',
  y: 'yes',
  n: 'no',
  arrowright: 'next',
}

export function shortcutOf(event: Pick<KeyboardEvent, 'key' | 'ctrlKey' | 'metaKey' | 'altKey'>): string | undefined {
  const key = event.key.toLowerCase()
  if (event.altKey) return undefined
  if (event.ctrlKey || event.metaKey) return key === 'z' ? 'undo' : undefined
  return /^[1-9]$/.test(key) ? `option-${key}` : keys[key]
}

const busy =
  'input, textarea, select, [contenteditable], [role="tab"], [role="dialog"], [role="listbox"], [role="menu"]'

export function useShortcuts(enabled: () => boolean) {
  function onKey(event: KeyboardEvent) {
    if (!enabled()) return
    if (event.defaultPrevented || event.repeat || event.shiftKey) return
    const name = shortcutOf(event)
    if (!name || (event.target as HTMLElement | null)?.closest?.(busy)) return
    // A window is open over the game: its own keys only
    if (document.querySelector('.p-dialog-mask, [role="menu"]:not([aria-hidden="true"]).p-menu-overlay')) return
    const button = [...document.querySelectorAll<HTMLButtonElement>(`[data-shortcut~="${name}"]`)].find(
      (b) => !b.disabled && b.offsetParent !== null,
    )
    if (!button) return
    event.preventDefault()
    button.click()
  }
  onMounted(() => window.addEventListener('keydown', onKey))
  onBeforeUnmount(() => window.removeEventListener('keydown', onKey))
}
