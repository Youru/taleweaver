<script setup lang="ts">
import { laidImage } from '@/shared/lib/tiles'
import { computed, ref, useId, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import type { TableHint } from '@/features/ai'
import type { Cell } from '@/features/games'
import { figureLabel, tokenLabel } from '@/shared/lib/figureNames'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import type { BoardLayout, FigureShape, Selection } from '../lib/layout'
import type { ReachCell } from '../lib/movePreview'
import { lanePath, LATE_START } from '../lib/boardLines'
import { cellAt, fitBox, panBox, zoomBox, type ViewBox } from '../lib/viewport'

/**
 * Draws the board and turns pointer gestures into intentions: select something, move a figure
 * (drag it, or tap a square) or the selected token (drag it), pan (drag the background), zoom (wheel, buttons). No rules here.
 */
const props = defineProps<{
  layout: BoardLayout
  selected: Selection | null
  label: string
  /** The AI's plan for the acting figure: where it should go, whom it targets. */
  hint?: TableHint
  /** Squares to show first (e.g. the attacker and its target), instead of the whole board. */
  focus?: { x: number; y: number; w: number; h: number }
  /** Figures stay put: dragging only pans (a board to look at, as in the duel window). */
  readonly?: boolean
  /** The board stays on the left: something floats over the right. */
  leftAligned?: boolean
  /** A duel: its attacker and target stand out, the other figures fade. */
  marks?: { attacker?: string; target?: string }
  /** The movement preview of the selected figure: the squares it may end on. */
  reach?: ReachCell[]
  /** Opponents a Ranged Attack of the selected adventurer may target. */
  inRange?: string[]
}>()
const emit = defineEmits<{
  select: [selection: Selection | null]
  move: [figure: string, to: Cell]
  moveToken: [token: string, to: Cell]
  /** A tap on a square with nothing to select. */
  tap: [cell: Cell]
}>()

/** SVG units per square. */
const S = 100

const { t, te } = useI18n()
const { language } = storeToRefs(usePreferences())
const svg = useTemplateRef<SVGSVGElement>('svg')
const clipId = `figure-clip-${useId()}`
const fogId = `fog-${useId()}`

const full = computed(() => {
  const { left, top, width, height } = props.layout
  const box = fitBox((width - left) * S, (height - top) * S, S / 4)
  return { ...box, x: box.x + left * S, y: box.y + top * S }
})
/** The focus, in SVG units, with a square of margin. */
const focused = computed(() => {
  const f = props.focus
  return f ? { x: (f.x - 1) * S, y: (f.y - 1) * S, w: (f.w + 2) * S, h: (f.h + 2) * S } : undefined
})
const home = computed(() => focused.value ?? full.value)
const box = ref<ViewBox>(home.value)
// A new board (encounter, diagram placed) or a new focus: show it.
watch(
  () => [props.layout.width, props.layout.height, JSON.stringify(props.focus)],
  () => (box.value = home.value),
)

function toSvg(event: { clientX: number; clientY: number }) {
  const ctm = svg.value?.getScreenCTM()
  if (!ctm) return { x: 0, y: 0 }
  const point = new DOMPoint(event.clientX, event.clientY).matrixTransform(ctm.inverse())
  return { x: point.x, y: point.y }
}

function zoom(factor: number, center = { x: box.value.x + box.value.w / 2, y: box.value.y + box.value.h / 2 }) {
  box.value = zoomBox(box.value, factor, center, full.value)
}

function onWheel(event: WheelEvent) {
  zoom(event.deltaY < 0 ? 1.2 : 1 / 1.2, toSvg(event))
}

interface Gesture {
  pointerId: number
  clientX: number
  clientY: number
  /** Pixels per SVG unit when the gesture started. */
  scale: number
  startBox: ViewBox
  target: Selection | null
  moved: boolean
}
let gesture: Gesture | null = null

/** Two fingers on the board: pinch to zoom around their middle. */
const pointers = new Map<number, { x: number; y: number }>()
let pinch: { distance: number; startBox: ViewBox; center: { x: number; y: number } } | null = null

function spread() {
  const [a, b] = [...pointers.values()]
  return a && b
    ? { distance: Math.hypot(a.x - b.x, a.y - b.y), middle: { clientX: (a.x + b.x) / 2, clientY: (a.y + b.y) / 2 } }
    : null
}

/** The square under a point of the screen, or null outside the board (used to drop a figure from outside). */
function cellAtClient(clientX: number, clientY: number): Cell | null {
  const rect = svg.value?.getBoundingClientRect()
  if (!rect || clientX < rect.left || clientX > rect.right || clientY < rect.top || clientY > rect.bottom) return null
  const cell = cellAt(toSvg({ clientX, clientY }), S)
  return cell.x >= 0 && cell.y >= 0 && cell.x < props.layout.width && cell.y < props.layout.height ? cell : null
}
defineExpose({ cellAtClient })
/** Where the dragged figure is, in SVG units. */
const drag = ref<{ id: string; x: number; y: number } | null>(null)
/** How far the selected token was dragged, in SVG units. */
const tokenDrag = ref<{ id: string; x: number; y: number } | null>(null)

function targetOf(element: EventTarget | null): Selection | null {
  const found = (element as Element | null)?.closest?.('[data-figure],[data-token],[data-area]')
  if (!found) return null
  const figure = found.getAttribute('data-figure')
  if (figure) return { kind: 'figure', id: figure }
  const token = found.getAttribute('data-token')
  if (token) return { kind: 'token', id: token }
  return { kind: 'area', id: found.getAttribute('data-area') ?? '' }
}

function onPointerDown(event: PointerEvent) {
  if (event.pointerType === 'mouse' && event.button !== 0) return
  svg.value?.setPointerCapture?.(event.pointerId)
  pointers.set(event.pointerId, { x: event.clientX, y: event.clientY })
  const two = pointers.size === 2 ? spread() : null
  if (two) {
    // A second finger: the gesture becomes a pinch (no drag, no tap).
    pinch = { distance: two.distance, startBox: box.value, center: toSvg(two.middle) }
    gesture = null
    drag.value = null
    tokenDrag.value = null
    return
  }
  if (pinch) return
  gesture = {
    pointerId: event.pointerId,
    clientX: event.clientX,
    clientY: event.clientY,
    scale: svg.value?.getScreenCTM()?.a ?? 1,
    startBox: box.value,
    target: targetOf(event.target),
    moved: false,
  }
}

function onPointerMove(event: PointerEvent) {
  if (pointers.has(event.pointerId)) pointers.set(event.pointerId, { x: event.clientX, y: event.clientY })
  if (pinch) {
    const two = spread()
    if (two && pinch.distance > 0)
      box.value = zoomBox(pinch.startBox, two.distance / pinch.distance, pinch.center, full.value)
    return
  }
  if (!gesture || gesture.pointerId !== event.pointerId) return
  const dx = event.clientX - gesture.clientX
  const dy = event.clientY - gesture.clientY
  if (!gesture.moved && Math.hypot(dx, dy) < 6) return
  gesture.moved = true
  if (gesture.target?.kind === 'figure' && !props.readonly) {
    drag.value = { id: gesture.target.id, ...toSvg(event) }
  } else if (gesture.target?.kind === 'token' && !props.readonly && isSelected('token', gesture.target.id)) {
    // Only once picked: tokens cover the board, and a drag on them pans it
    tokenDrag.value = { id: gesture.target.id, x: dx / gesture.scale, y: dy / gesture.scale }
  } else {
    box.value = panBox(gesture.startBox, dx / gesture.scale, dy / gesture.scale)
  }
}

function onPointerUp(event: PointerEvent) {
  pointers.delete(event.pointerId)
  if (pinch) {
    if (pointers.size === 0) pinch = null
    return
  }
  if (!gesture || gesture.pointerId !== event.pointerId) return
  const { target, moved } = gesture
  gesture = null
  if (target?.kind === 'figure' && moved && drag.value) {
    emit('move', target.id, cellAt(drag.value, S))
    // A dragged figure stays selected (a second tap on it lets it go)
    if (!isSelected(target.kind, target.id)) emit('select', target)
  } else if (moved && tokenDrag.value) {
    const token = props.layout.tokens.find((tk) => tk.id === tokenDrag.value?.id)
    const by = { x: Math.round(tokenDrag.value.x / S), y: Math.round(tokenDrag.value.y / S) }
    if (token && (by.x || by.y)) emit('moveToken', token.id, { x: token.x + by.x, y: token.y + by.y })
  } else if (!moved) {
    if (target) emit('select', target)
    else emit('tap', cellAt(toSvg(event), S))
  }
  drag.value = null
  tokenDrag.value = null
}

function onPointerCancel(event: PointerEvent) {
  pointers.delete(event.pointerId)
  if (pointers.size === 0) pinch = null
  gesture = null
  drag.value = null
  tokenDrag.value = null
}

function isSelected(kind: Selection['kind'], id: string) {
  return props.selected?.kind === kind && props.selected.id === id
}

function figureTransform(figure: FigureShape) {
  if (drag.value?.id === figure.id) {
    const half = (figure.size * S) / 2
    return `translate(${drag.value.x - figure.x * S - half} ${drag.value.y - figure.y * S - half})`
  }
  if (!figure.onToken) return undefined
  // On a round token: smaller, against the square's bottom right corner, so the token shows
  const cx = (figure.x + figure.size) * S
  const cy = (figure.y + figure.size) * S
  return `translate(${cx} ${cy}) scale(0.6) translate(${-cx} ${-cy})`
}

function select(selection: Selection) {
  emit('select', selection)
}
</script>

<template>
  <div class="canvas">
    <div class="tools">
      <Button
        icon="pi pi-plus"
        severity="secondary"
        text
        rounded
        size="small"
        :aria-label="t('table.zoomIn')"
        :title="t('table.zoomIn')"
        @click="zoom(1.4)"
      />
      <Button
        icon="pi pi-minus"
        severity="secondary"
        text
        rounded
        size="small"
        :aria-label="t('table.zoomOut')"
        :title="t('table.zoomOut')"
        @click="zoom(1 / 1.4)"
      />
      <Button
        icon="pi pi-refresh"
        severity="secondary"
        text
        rounded
        size="small"
        :aria-label="t('table.fit')"
        :title="t('table.fit')"
        @click="box = home"
      />
      <!-- Tools of the container (full screen…) -->
      <slot name="tools" />
    </div>
    <svg
      ref="svg"
      :viewBox="`${box.x} ${box.y} ${box.w} ${box.h}`"
      :preserveAspectRatio="leftAligned ? 'xMinYMid meet' : 'xMidYMid meet'"
      role="img"
      :aria-label="label"
      @wheel.prevent="onWheel"
      @pointerdown="onPointerDown"
      @pointermove="onPointerMove"
      @pointerup="onPointerUp"
      @pointercancel="onPointerCancel"
    >
      <defs>
        <clipPath :id="clipId" clipPathUnits="objectBoundingBox">
          <circle cx="0.5" cy="0.5" r="0.5" />
        </clipPath>
        <pattern :id="fogId" width="40" height="40" patternUnits="userSpaceOnUse" patternTransform="rotate(35)">
          <rect width="40" height="40" fill="#14161a" />
          <rect width="20" height="40" fill="#1b1e24" />
        </pattern>
      </defs>

      <g v-for="tile in layout.tiles" :key="tile.key" class="tile">
        <template v-if="tile.hidden">
          <g
            class="fog"
            :class="{ selected: isSelected('area', tile.hidden.id) }"
            :data-area="tile.hidden.id"
            role="button"
            tabindex="0"
            :aria-label="t('table.hiddenArea', { name: pick(tile.hidden.name, language) || tile.hidden.id })"
            @keydown.enter="select({ kind: 'area', id: tile.hidden.id })"
          >
            <rect :x="tile.x * S" :y="tile.y * S" :width="tile.w * S" :height="tile.h * S" :fill="`url(#${fogId})`" />
            <text :x="(tile.x + tile.w / 2) * S" :y="(tile.y + tile.h / 2) * S">?</text>
          </g>
        </template>
        <template v-else>
          <title>{{ t('table.tile', { name: tile.label }) }}</title>
          <image v-if="tile.href" :href="tile.href" v-bind="laidImage(tile, tile.side, S)" preserveAspectRatio="none" />
          <rect v-else class="missing" :x="tile.x * S" :y="tile.y * S" :width="tile.w * S" :height="tile.h * S" />
        </template>
        <rect
          v-if="tile.masked"
          class="masked"
          :x="tile.x * S"
          :y="tile.y * S"
          :width="tile.w * S"
          :height="tile.h * S"
        >
          <title>{{ t('table.masked') }}</title>
        </rect>
        <rect class="tile-edge" :x="tile.x * S" :y="tile.y * S" :width="tile.w * S" :height="tile.h * S" />
      </g>

      <g class="elevation" aria-hidden="true">
        <line v-for="l in layout.ledges" :key="l.key" :x1="l.x1 * S" :y1="l.y1 * S" :x2="l.x2 * S" :y2="l.y2 * S" />
      </g>

      <g v-for="zone in layout.zones" :key="zone.key" class="zone">
        <rect :x="zone.x * S + 4" :y="zone.y * S + 4" :width="zone.w * S - 8" :height="zone.h * S - 8" />
        <text
          :x="(zone.x + zone.w / 2) * S"
          :y="(zone.y + zone.h / 2) * S"
          :transform="
            zone.h > zone.w ? `rotate(-90 ${(zone.x + zone.w / 2) * S} ${(zone.y + zone.h / 2) * S})` : undefined
          "
        >
          {{
            zone.kind === 'startingZone' ? t('table.start') : zone.kind === LATE_START ? t('table.lateStart') : zone.key
          }}
        </text>
      </g>

      <g
        v-for="current in layout.currents"
        :key="current.key"
        class="current"
        :class="{ rapid: current.rapid }"
        :transform="`translate(${current.x * S} ${current.y * S}) rotate(${current.angle})`"
      >
        <title>{{ t('table.current', { strength: current.strength }) }}</title>
        <path class="under" :d="lanePath(current.length, S)" />
        <path :d="lanePath(current.length, S)" />
      </g>

      <g
        v-for="token in layout.tokens"
        :key="token.id"
        class="token"
        :class="{ selected: isSelected('token', token.id) }"
        :data-token="token.id"
        :transform="tokenDrag?.id === token.id ? `translate(${tokenDrag.x} ${tokenDrag.y})` : undefined"
        role="button"
        tabindex="0"
        :aria-label="t('table.token', { token: tokenLabel(token.key, t, te) })"
        @keydown.enter="select({ kind: 'token', id: token.id })"
      >
        <image
          v-if="token.href"
          :href="token.href"
          :x="(token.x + token.w / 2 - (token.turned ? token.h : token.w) / 2) * S + 4"
          :y="(token.y + token.h / 2 - (token.turned ? token.w : token.h) / 2) * S + 4"
          :width="(token.turned ? token.h : token.w) * S - 8"
          :height="(token.turned ? token.w : token.h) * S - 8"
          preserveAspectRatio="none"
          :clip-path="token.round ? `url(#${clipId})` : undefined"
          :transform="
            token.angle
              ? `rotate(${token.angle} ${(token.x + token.w / 2) * S} ${(token.y + token.h / 2) * S})`
              : undefined
          "
        />
        <rect
          v-else
          class="missing"
          :x="token.x * S + 8"
          :y="token.y * S + 8"
          :width="token.w * S - 16"
          :height="token.h * S - 16"
        />
        <rect
          v-if="isSelected('token', token.id)"
          class="selection"
          :x="token.x * S"
          :y="token.y * S"
          :width="token.w * S"
          :height="token.h * S"
        />
      </g>

      <g v-if="reach?.length" class="reach" aria-hidden="true">
        <rect
          v-for="r in reach"
          :key="`reach-${r.x},${r.y}`"
          :class="{ extra: r.extra }"
          :x="r.x * S + 2"
          :y="r.y * S + 2"
          :width="r.size * S - 4"
          :height="r.size * S - 4"
          rx="6"
        />
        <text
          v-for="r in reach"
          :key="`reach-cost-${r.x},${r.y}`"
          :x="(r.x + r.size) * S - 8"
          :y="(r.y + r.size) * S - 8"
          text-anchor="end"
        >
          {{ r.cost }}
        </text>
      </g>

      <g v-for="(m, index) in hint?.moves ?? []" :key="`hint-${index}`" class="hint" aria-hidden="true">
        <line
          :x1="(m.from.x + m.size / 2) * S"
          :y1="(m.from.y + m.size / 2) * S"
          :x2="(m.to.x + m.size / 2) * S"
          :y2="(m.to.y + m.size / 2) * S"
        />
        <rect :x="m.to.x * S + 6" :y="m.to.y * S + 6" :width="m.size * S - 12" :height="m.size * S - 12" rx="12" />
      </g>

      <g
        v-for="figure in layout.figures"
        :key="figure.id"
        class="figure"
        :class="[
          figure.kind,
          {
            targeted: hint?.targets.includes(figure.id),
            'in-range': inRange?.includes(figure.id),
            'duel-attacker': marks?.attacker === figure.id,
            'duel-target': marks?.target === figure.id,
            faded: !!marks && marks.attacker !== figure.id && marks.target !== figure.id,
            acting: figure.acting,
            aggro: figure.aggro,
            friendly: figure.friendly,
            selected: isSelected('figure', figure.id),
            dragged: drag?.id === figure.id,
            large: figure.size > 1,
          },
        ]"
        :data-figure="figure.id"
        :transform="figureTransform(figure)"
        role="button"
        tabindex="0"
        :aria-label="t('table.figure', { name: figureLabel(figure.name) })"
        @keydown.enter="select({ kind: 'figure', id: figure.id })"
      >
        <circle
          v-if="marks?.target === figure.id"
          class="halo"
          :cx="(figure.x + figure.size / 2) * S"
          :cy="(figure.y + figure.size / 2) * S"
          :r="figure.size * S * 0.62"
        />
        <circle
          class="base"
          :cx="(figure.x + figure.size / 2) * S"
          :cy="(figure.y + figure.size / 2) * S"
          :r="figure.size * S * 0.44"
        />
        <image
          v-if="figure.href"
          :href="figure.href"
          :x="(figure.x + figure.size * 0.06) * S"
          :y="(figure.y + figure.size * 0.06) * S"
          :width="figure.size * S * 0.88"
          :height="figure.size * S * 0.88"
          :preserveAspectRatio="figure.portrait ? 'xMidYMid slice' : 'xMinYMid slice'"
          :clip-path="`url(#${clipId})`"
        />
        <circle
          class="ring"
          :cx="(figure.x + figure.size / 2) * S"
          :cy="(figure.y + figure.size / 2) * S"
          :r="figure.size * S * 0.44"
        />
        <circle
          class="badge"
          :cx="(figure.x + figure.size * 0.78) * S"
          :cy="(figure.y + figure.size * 0.78) * S"
          r="18"
        />
        <text class="badge-text" :x="(figure.x + figure.size * 0.78) * S" :y="(figure.y + figure.size * 0.78) * S">
          {{ figure.label }}
        </text>
      </g>
    </svg>
  </div>
</template>

<style scoped>
.canvas {
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
  min-height: 0;
  height: 100%;
}
svg {
  display: block;
  flex: 1;
  min-height: 0;
  width: 100%;
  background: var(--board-ground, #1b1b1b);
  border-radius: var(--p-content-border-radius);
  touch-action: none;
  user-select: none;
}
.tools {
  display: flex;
  justify-content: flex-end;
  gap: 0.3rem;
}
.tile-edge {
  fill: none;
  stroke: rgb(0 0 0 / 0.6);
  stroke-width: 3;
  pointer-events: none;
}
.missing {
  fill: #333;
  stroke: #666;
  stroke-dasharray: 10 6;
}
.fog {
  cursor: pointer;
}
.fog text {
  fill: #6b7280;
  font-size: 160px;
  font-weight: 700;
  text-anchor: middle;
  dominant-baseline: central;
}
.fog.selected rect,
.fog:focus-visible rect {
  stroke: #fbbf24;
  stroke-width: 10;
}
.elevation,
.zone,
.current {
  pointer-events: none;
}
.elevation line {
  stroke: #fff;
  stroke-dasharray: 10 8;
  stroke-width: 5;
  stroke-linecap: round;
}
.masked {
  fill: rgb(20 22 26 / 0.62);
}
.zone rect {
  fill: rgb(56 189 248 / 0.18);
  stroke: #38bdf8;
  stroke-width: 6;
}
.zone text {
  fill: #fff;
  font-size: 34px;
  font-weight: 700;
  letter-spacing: 0.1em;
  text-anchor: middle;
  dominant-baseline: middle;
  text-transform: uppercase;
  paint-order: stroke;
  stroke: rgb(0 0 0 / 0.7);
  stroke-width: 6px;
}
.current path {
  fill: none;
  stroke: #38bdf8;
  stroke-width: 7;
  stroke-linecap: round;
  stroke-linejoin: round;
}
.current.rapid path {
  stroke: #4ade80;
}
.current path.under {
  stroke: rgb(0 0 0 / 0.55);
  stroke-width: 13;
}
.token,
.figure {
  cursor: pointer;
}
.token:hover image,
.token:focus-visible image {
  filter: brightness(1.25);
}
.token .selection {
  fill: none;
  stroke: #fbbf24;
  stroke-width: 8;
}
.token:focus-visible,
.figure:focus-visible,
.fog:focus-visible {
  outline: none;
}
.figure .base {
  fill: #e5e5e5;
}
/* A large base hides most of its cells: let the terrain printed or laid under it show through */
.figure.large .base {
  fill-opacity: 0.35;
}
.figure.large image {
  opacity: 0.7;
}
.figure .ring {
  fill: none;
  stroke: #dc2626;
  stroke-width: 7;
}
/* The books' colours: the adventurers' side in green, the opponents in red */
.figure.adventurer .ring,
.figure.friendly .ring {
  stroke: #4caf3e;
}
.figure.aggro .ring {
  stroke-dasharray: 14 8;
}
.figure.acting .ring {
  stroke: #f59e0b;
  stroke-width: 12;
  animation: pulse 1.2s ease-in-out infinite;
}
.reach rect {
  fill: rgb(56 189 248 / 0.28);
  stroke: rgb(56 189 248 / 0.9);
  stroke-width: 2;
  pointer-events: none;
}
.reach rect.extra {
  fill: rgb(250 204 21 / 0.22);
  stroke: rgb(250 204 21 / 0.85);
  stroke-dasharray: 8 5;
}
.reach text {
  fill: #fff;
  font-size: 22px;
  font-weight: 600;
  paint-order: stroke;
  stroke: rgb(0 0 0 / 0.7);
  stroke-width: 4px;
  pointer-events: none;
}
.hint {
  pointer-events: none;
}
.hint line {
  stroke: #f59e0b;
  stroke-width: 8;
  stroke-dasharray: 16 12;
  stroke-linecap: round;
}
.hint rect {
  fill: rgb(245 158 11 / 0.25);
  stroke: #f59e0b;
  stroke-width: 8;
  stroke-dasharray: 16 10;
}
.figure.faded {
  opacity: 0.45;
}
.figure .halo {
  fill: rgb(244 63 94 / 0.25);
  stroke: #f43f5e;
  stroke-width: 8;
  stroke-dasharray: 14 10;
  animation: spin 6s linear infinite;
  transform-box: fill-box;
  transform-origin: center;
}
.figure.duel-target .ring {
  stroke: #f43f5e;
  stroke-width: 14;
}
.figure.duel-attacker .ring {
  stroke: #f59e0b;
  stroke-width: 14;
}
@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}
.figure.in-range .ring {
  stroke: #a78bfa;
  stroke-width: 12;
  stroke-dasharray: 4 6;
}
.figure.targeted .ring {
  stroke: #f43f5e;
  stroke-width: 14;
  stroke-dasharray: 10 8;
}
.figure.selected .ring,
.figure:focus-visible .ring {
  stroke: #fbbf24;
  stroke-width: 14;
}
.figure.dragged {
  opacity: 0.8;
  cursor: grabbing;
}
.badge {
  fill: #111;
  stroke: #fff;
  stroke-width: 3;
}
.badge-text {
  fill: #fff;
  font-size: 22px;
  font-weight: 700;
  text-anchor: middle;
  dominant-baseline: central;
  pointer-events: none;
}
@keyframes pulse {
  50% {
    stroke-opacity: 0.4;
  }
}
@media (prefers-reduced-motion: reduce) {
  .figure.acting .ring,
  .figure .halo {
    animation: none;
  }
}
</style>
