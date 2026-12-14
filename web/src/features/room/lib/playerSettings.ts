import { reactive, watch } from 'vue'

/** A phone's own settings (room-spec §5.2-5.3, ⚙): kept on the phone only. */
export interface PlayerSettings {
  /** Vibrate when it is the seat's turn. */
  vibrate: boolean
  /** Show the adventurer whose turn starts. */
  autoFollow: boolean
  /** Keep the screen on during the game (Screen Wake Lock API). */
  keepAwake: boolean
}

const key = 'taleweaver.room.settings'
const defaults: PlayerSettings = { vibrate: true, autoFollow: true, keepAwake: true }

function load(): PlayerSettings {
  try {
    return { ...defaults, ...(JSON.parse(localStorage.getItem(key) ?? '{}') as Partial<PlayerSettings>) }
  } catch {
    return { ...defaults }
  }
}

let settings: PlayerSettings | undefined

export function usePlayerSettings(): PlayerSettings {
  if (!settings) {
    settings = reactive(load())
    watch(settings, (value) => {
      try {
        localStorage.setItem(key, JSON.stringify(value))
      } catch {
        // not kept: fine for this page
      }
    })
  }
  return settings
}
