<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Menu from 'primevue/menu'
import Message from 'primevue/message'
import Skeleton from 'primevue/skeleton'
import Tag from 'primevue/tag'
import type { TableHint } from '@/features/ai'
import type { Combatant } from '@/features/catalog'
import type { AdventurerState, Cell, EncounterCommand, EncounterState, LogEntry } from '@/features/games'
import type { ScenarioNode } from '@/features/scenarios'
import { figureLabel } from '@/shared/lib/figureNames'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { useBoardPieces } from '../api/queries'
import { boardLayout, type Selection } from '../lib/layout'
import BoardCanvas from './BoardCanvas.vue'
import TableSelection from './TableSelection.vue'
import { useMovePreview } from '../lib/movePreview'
import { useRangePreview } from '../lib/rangePreview'

/**
 * The table: the board, what is selected on it and what to do with it. Used alone (table page)
 * or beside the GM's panels (play page). It only speaks in encounter commands.
 */
const props = defineProps<{
  node: ScenarioNode | undefined
  encounter: EncounterState
  cards: Map<string, Combatant>
  /** Reports are refused right now (a question other than an AI step is pending). Moves are always allowed. */
  locked: boolean
  /** The AI's plan for the acting figure, drawn on the board. */
  hint?: TableHint
  /** The table the players see: combatants still to place are never named (they would tell what is coming). */
  forPlayers?: boolean
  /** The page shows the selected piece's actions elsewhere (beside the table): none over the board. */
  selectionOutside?: boolean
  /** Combatants that just appeared (totem, event): the players know, so they are always offered to place. */
  arrived?: Set<string>
  /** The party: an adventurer's Health and SP in the selection. */
  party?: AdventurerState[]
  /** The journal: what the selected figure paid this turn. */
  log?: LogEntry[]
  /** The board can take the whole width (the page folds its column away). */
  foldable?: boolean
  /** Address of the table alone: offered beside the full screen, for a second screen. */
  windowUrl?: string
}>()
const emit = defineEmits<{ command: [command: EncounterCommand]; duel: [figure: string] }>()

/**
 * Full screen is the table alone, on this screen: what the players may see, with `head` above the board.
 * The whole document goes full screen (dialogs and menus live in the body) and the table covers it,
 * which also works where the browser refuses full screen.
 */
const expanded = ref(false)
const playersWatch = computed(() => props.forPlayers || expanded.value)
function syncFullScreen() {
  if (!document.fullscreenElement) expanded.value = false
}
onMounted(() => document.addEventListener('fullscreenchange', syncFullScreen))
onBeforeUnmount(() => {
  document.removeEventListener('fullscreenchange', syncFullScreen)
  if (expanded.value && document.fullscreenElement) void document.exitFullscreen()
})
async function expand() {
  // What the GM had picked may not be for the players' eyes
  selected.value = null
  showHidden.value = false
  expanded.value = true
  try {
    await document.documentElement.requestFullscreen()
  } catch {
    // refused or unsupported: the table still covers the page
  }
}
async function collapse() {
  expanded.value = false
  if (document.fullscreenElement) await document.exitFullscreen()
}
const displayMenu = useTemplateRef<{ toggle: (event: Event) => void }>('displayMenu')
const displays = computed(() => [
  { label: t('table.fullScreenHere'), icon: 'pi pi-window-maximize', command: () => void expand() },
  { label: t('table.openTable'), icon: 'pi pi-external-link', url: props.windowUrl, target: '_blank' },
])
function toggleTableOnly(event: Event) {
  if (expanded.value) void collapse()
  else if (props.windowUrl) displayMenu.value?.toggle(event)
  else void expand()
}
const tableOnlyLabel = computed(() => {
  if (expanded.value) return t('table.exitFullScreen')
  return props.windowUrl ? t('table.showTable') : t('table.fullScreen')
})

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const pieces = useBoardPieces()
const layout = computed(() => boardLayout(props.node, props.encounter, pieces.data.value))

/** What is selected on the table; shared with the page (e.g. a combatant picked in a list). */
const selected = defineModel<Selection | null>('selected', { default: null })

const wide = defineModel<boolean>('wide', { default: false })

/** The GM's movement preview of the selected figure (never on the players' table). */
const moves = useMovePreview({
  layout,
  encounter: computed(() => props.encounter),
  selected,
  cards: computed(() => props.cards),
  party: computed(() => props.party),
})
const reach = computed(() => (props.forPlayers ? undefined : moves.cells.value))
/** The GM's Ranged Attack preview of the selected adventurer (never on the players' table). */
const ranged = useRangePreview({
  layout,
  encounter: computed(() => props.encounter),
  selected,
  party: computed(() => props.party),
})
const inRange = computed(() => (props.forPlayers ? undefined : ranged.targets.value.map((r) => r.id)))
// Forget a selection that left the board (defeated, token removed, area revealed).
watch(layout, (now) => {
  const s = selected.value
  if (!s) return
  const still =
    s.kind === 'figure'
      ? now.figures.some((f) => f.id === s.id) || now.unplacedFigures.some((f) => f.id === s.id)
      : s.kind === 'token'
        ? now.tokens.some((tk) => tk.id === s.id)
        : now.tiles.some((tile) => tile.hidden?.id === s.id)
  if (!still) selected.value = null
})

/**
 * Figures to place shown under the board: the adventurers, the acting combatant and those that just
 * appeared; the encounter's other combatants only when the GM asks (never on the players' table), so
 * as not to tell what is coming.
 */
const showHidden = ref(false)
const hiddenUnplaced = computed(() =>
  layout.value.unplacedFigures.filter(
    (f) => f.kind === 'combatant' && f.id !== props.encounter.activation?.figures[0] && !props.arrived?.has(f.id),
  ),
)
const toPlace = computed(() =>
  layout.value.unplacedFigures.filter(
    (f) => !hiddenUnplaced.value.includes(f) || (showHidden.value && !playersWatch.value),
  ),
)

const selectedUnplaced = computed(() =>
  selected.value?.kind === 'figure' ? layout.value.unplacedFigures.find((f) => f.id === selected.value?.id) : undefined,
)

const canvas = useTemplateRef<InstanceType<typeof BoardCanvas>>('canvas')

/** A figure "to place" dragged from its button onto the board (works with a finger too). */
const placing = ref<{ id: string; name: string; x: number; y: number; moved: boolean } | null>(null)

function startPlacing(event: PointerEvent, figure: { id: string; name: string }) {
  if (event.pointerType === 'mouse' && event.button !== 0) return
  event.preventDefault()
  const start = { x: event.clientX, y: event.clientY }
  placing.value = { ...figure, ...start, moved: false }
  const onMove = (e: PointerEvent) => {
    if (!placing.value) return
    const moved = placing.value.moved || Math.hypot(e.clientX - start.x, e.clientY - start.y) > 6
    placing.value = { ...placing.value, x: e.clientX, y: e.clientY, moved }
  }
  const onUp = (e: PointerEvent) => {
    window.removeEventListener('pointermove', onMove)
    window.removeEventListener('pointerup', onUp)
    const current = placing.value
    placing.value = null
    if (!current) return
    const cell = current.moved ? canvas.value?.cellAtClient(e.clientX, e.clientY) : null
    selected.value = { kind: 'figure', id: current.id }
    if (cell) move(current.id, cell)
  }
  window.addEventListener('pointermove', onMove)
  window.addEventListener('pointerup', onUp)
}

function move(figure: string, to: Cell) {
  emit('command', { type: 'move', figure, to })
}

function moveToken(token: string, to: Cell) {
  if (to.x >= 0 && to.y >= 0) emit('command', { type: 'correct', field: 'token', item: token, to })
}

/** A second tap on the selected piece lets it go, and with it the movement range. */
function select(selection: Selection | null) {
  const s = selected.value
  selected.value = s && selection && s.kind === selection.kind && s.id === selection.id ? null : selection
}

/** Escape lets the selection go, to see the board without the movement range. */
function onKey(e: KeyboardEvent) {
  if (e.key !== 'Escape' || e.defaultPrevented || !selected.value) return
  // Not while typing, nor when Escape closes a dialog or a menu
  const target = e.target as HTMLElement | null
  if (target?.closest('input, textarea, select, [contenteditable], [role="dialog"], [role="listbox"], [role="menu"]'))
    return
  selected.value = null
}
onMounted(() => window.addEventListener('keydown', onKey))
onBeforeUnmount(() => window.removeEventListener('keydown', onKey))

/** A tap on an empty square moves the selected figure there (the touch-friendly way to move). */
function tap(cell: Cell) {
  if (selected.value?.kind === 'figure') move(selected.value.id, cell)
  else selected.value = null
}
</script>

<template>
  <div class="table" :class="{ expanded }">
    <div v-if="expanded && $slots.head" class="head"><slot name="head" /></div>
    <div class="stage">
      <Skeleton v-if="pieces.isPending.value" height="100%" />
      <Message v-else-if="pieces.isError.value" severity="warn">{{ t('table.unavailable') }}</Message>
      <BoardCanvas
        v-else
        ref="canvas"
        class="board"
        :layout="layout"
        :selected="selected"
        :hint="hint"
        :left-aligned="wide && !expanded"
        :reach="reach"
        :in-range="inRange"
        :label="t('table.title', { name: pick(node?.name, language) })"
        @select="select"
        @move="move"
        @move-token="moveToken"
        @tap="tap"
      >
        <template #tools>
          <Button
            v-if="foldable && !expanded"
            :icon="wide ? 'pi pi-angle-double-left' : 'pi pi-angle-double-right'"
            :label="wide ? t('table.narrow') : t('table.wide')"
            severity="secondary"
            text
            rounded
            size="small"
            :aria-pressed="wide"
            @click="wide = !wide"
          />
          <Button
            :icon="expanded ? 'pi pi-window-minimize' : 'pi pi-window-maximize'"
            :label="windowUrl || expanded ? tableOnlyLabel : undefined"
            severity="secondary"
            text
            rounded
            size="small"
            :aria-label="tableOnlyLabel"
            :title="tableOnlyLabel"
            :aria-haspopup="windowUrl && !expanded ? 'true' : undefined"
            @click="toggleTableOnly"
          />
          <Menu v-if="windowUrl" ref="displayMenu" :model="displays" popup />
        </template>
      </BoardCanvas>
      <TableSelection
        v-if="selected && (expanded || !selectionOutside)"
        class="overlay"
        :selection="selected"
        :layout="layout"
        :encounter="encounter"
        :node="node"
        :cards="cards"
        :locked="locked"
        :party="party"
        :log="log"
        @command="emit('command', $event)"
        @duel="emit('duel', $event)"
        @close="selected = null"
      />
    </div>

    <div class="below">
      <p v-if="selectedUnplaced" class="hint">
        {{ t('table.tapToPlace', { name: figureLabel(selectedUnplaced.name) }) }}
      </p>
      <div v-if="toPlace.length || (hiddenUnplaced.length && !playersWatch)" class="unplaced">
        <span v-if="toPlace.length">{{ t('table.unplacedFigures') }}</span>
        <!-- As on the board: its picture and the number on its base -->
        <button
          v-for="figure in toPlace"
          :key="figure.id"
          type="button"
          class="to-place"
          :class="[figure.kind, { selected: selected?.id === figure.id }]"
          :title="figureLabel(figure.name)"
          :aria-label="figureLabel(figure.name)"
          @pointerdown="startPlacing($event, figure)"
          @keydown.enter="selected = { kind: 'figure', id: figure.id }"
        >
          <img v-if="figure.href" :src="figure.href" alt="" draggable="false" :class="{ standee: !figure.portrait }" />
          <span v-else class="initial">{{ (figure.label ?? figure.name[0] ?? '?').toUpperCase() }}</span>
          <span v-if="figure.href && figure.label" class="badge">{{ figure.label }}</span>
        </button>
        <Button
          v-if="hiddenUnplaced.length && !playersWatch"
          :label="showHidden ? t('table.hideHidden') : t('table.showHidden')"
          :icon="showHidden ? 'pi pi-eye-slash' : 'pi pi-eye'"
          size="small"
          severity="secondary"
          text
          @click="showHidden = !showHidden"
        />
      </div>
      <div v-if="layout.unplacedTokens.length" class="unplaced">
        <span>{{ t('table.unplacedTokens') }}</span>
        <Tag v-for="tk in layout.unplacedTokens" :key="tk.id" :value="tk.key" severity="info" />
      </div>
    </div>
    <div
      v-if="placing?.moved"
      class="ghost"
      :style="{ left: `${placing.x}px`, top: `${placing.y}px` }"
      aria-hidden="true"
    >
      {{ figureLabel(placing.name) }}
    </div>
  </div>
</template>

<style scoped>
.table {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  min-height: 0;
}
/* Under PrimeVue's dialogs and menus (1000 and up) */
.table.expanded {
  position: fixed;
  inset: 0;
  z-index: 900;
  box-sizing: border-box;
  padding: 0.75rem;
  background: #e6d6b4 var(--mid-parchment) center / cover;
}
.head {
  flex: none;
}
.stage {
  position: relative;
  flex: 1;
  min-height: 12rem;
}
.board {
  height: 100%;
}
/* Over the board, so that selecting never resizes it under the GM's finger. */
.overlay {
  position: absolute;
  left: 0.5rem;
  bottom: 0.5rem;
  max-width: min(28rem, calc(100% - 4.5rem));
  max-height: calc(100% - 1rem);
  overflow-y: auto;
  box-shadow: 0 4px 16px rgb(0 0 0 / 0.35);
}
.below {
  display: flex;
  flex-direction: column;
  gap: 0.4rem;
}
.unplaced {
  display: flex;
  flex-wrap: wrap;
  gap: 0.3rem;
  align-items: center;
  font-size: 0.85rem;
  color: var(--p-text-muted-color);
}
.to-place {
  position: relative;
  width: 2.75rem;
  height: 2.75rem;
  padding: 0;
  border: 3px solid var(--p-orange-500);
  border-radius: 50%;
  background: var(--p-surface-700);
  touch-action: none;
  cursor: grab;
}
.to-place.adventurer {
  border-color: var(--p-sky-500);
}
.to-place.selected {
  outline: 3px solid var(--p-primary-color);
  outline-offset: 2px;
}
.to-place:focus-visible {
  outline: 3px solid var(--p-primary-color);
  outline-offset: 2px;
}
.to-place img {
  width: 100%;
  height: 100%;
  border-radius: 50%;
  object-fit: cover;
  pointer-events: none;
}
/* A standee: its left part, as on the board */
.to-place img.standee {
  object-position: left center;
}
.to-place .initial {
  color: #fff;
  font-weight: 700;
}
.to-place .badge {
  position: absolute;
  right: -0.35rem;
  bottom: -0.35rem;
  min-width: 1.25rem;
  height: 1.25rem;
  border-radius: 0.65rem;
  background: #1f1f1f;
  color: #fff;
  font-size: 0.75rem;
  font-weight: 700;
  line-height: 1.25rem;
  text-align: center;
}
.ghost {
  position: fixed;
  z-index: 10;
  transform: translate(-50%, -50%);
  padding: 0.3rem 0.7rem;
  border-radius: 1rem;
  background: var(--p-primary-color);
  color: var(--p-primary-contrast-color);
  font-weight: 600;
  pointer-events: none;
  box-shadow: 0 4px 12px rgb(0 0 0 / 0.35);
}
.hint {
  margin: 0;
  font-size: 0.85rem;
  color: var(--p-text-muted-color);
}
</style>
