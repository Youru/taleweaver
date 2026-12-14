import { defineStore } from 'pinia'
import { ref, watch } from 'vue'
import type { Language } from './localized'

const storageKey = 'taleweaver.language'
const oddsKey = 'taleweaver.showOdds'
const autoAiKey = 'taleweaver.autoAi'
const wideBoardKey = 'taleweaver.wideBoard'

function initialLanguage(): Language {
  try {
    const stored = localStorage.getItem(storageKey)
    if (stored === 'fr' || stored === 'en') return stored
  } catch {
    // storage unavailable: default below
  }
  return 'fr'
}

function initialShowOdds(): boolean {
  try {
    return localStorage.getItem(oddsKey) !== 'false'
  } catch {
    return true
  }
}

function readFlag(key: string): boolean {
  try {
    return localStorage.getItem(key) === 'true'
  } catch {
    return false
  }
}

/** Reader preferences (client state only). */
export const usePreferences = defineStore('preferences', () => {
  const language = ref<Language>(initialLanguage())
  watch(language, (value) => {
    try {
      localStorage.setItem(storageKey, value)
    } catch {
      // not persisted: fine
    }
  })
  /** Show the odds of an attack or spell before the dice are rolled (some tables prefer not to know). */
  const showOdds = ref(initialShowOdds())
  watch(showOdds, (value) => {
    try {
      localStorage.setItem(oddsKey, String(value))
    } catch {
      // not persisted: fine
    }
  })
  /** The AI's auto mode: the steps the board is sure are false are answered without the GM. Off by default. */
  const autoAi = ref(readFlag(autoAiKey))
  watch(autoAi, (value) => {
    try {
      localStorage.setItem(autoAiKey, String(value))
    } catch {
      // not persisted: fine
    }
  })
  /** The GM's board over the whole width, the turn under it: the lists fold away. */
  const wideBoard = ref(readFlag(wideBoardKey))
  watch(wideBoard, (value) => {
    try {
      localStorage.setItem(wideBoardKey, String(value))
    } catch {
      // not persisted: fine
    }
  })
  return { language, showOdds, autoAi, wideBoard }
})
