<script setup lang="ts">
import { computed, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { printedElevation } from '@/features/ai'
import { figureArt, tokenImage, type BoardPieces } from '@/features/table'
import { assetUrl } from '@/shared/api/assets'
import type { DraftNode } from '../api/types'
import { diagramContext } from '../lib/diagrams'
import { lightImage } from '../lib/lightImage'
import { extentOf, mapOf, setupOf, START_ZONE, TILE, tokenRect, type DraftMap, type DraftSetup } from '../lib/map'
import { terrainFrame, TOKEN_COLORS } from '../lib/printable'

/**
 * The diagram of an encounter for print: tiles, terrain, tokens, figures and the starting zone,
 * drawn as the books do: each terrain token framed in the colour of its kind, each coloured token
 * ringed in its colour. A piece without a picture (BE1's tokens, cut out of no sheet yet) is drawn
 * all the same: its frame or its colour, and its name.
 * `columns` shows only some columns of squares (one half of a large map, printed across two pages):
 * the black frame is then left open on the side of the cut, so the two halves join. `span` is the
 * width given to every half, so that both print at the same scale; each half sits against the cut.
 */
const props = defineProps<{
  node: DraftNode
  pieces: BoardPieces | undefined
  columns?: { from: number; to: number; span: number }
  /**
   * A diagram of the encounter (what a hidden text lays during the fight): drawn bright over the
   * encounter's board, faded as the books print it (tiles, terrain, tokens and zones, no figures).
   */
  diagram?: { map: DraftMap; setup: DraftSetup }
  /** The tiles the encounter's earlier diagrams added (the board this diagram builds on), faded too. */
  under?: DraftMap[]
  /** At most this size of a square, in inches: a small diagram stays at the scale of the books. */
  maxSquare?: number
}>()

const S = 100
/** The black frame of the board around each tile and each terrain token laid off the tiles. */
const BORDER = 10
const { t } = useI18n()
const clipId = `print-clip-${useId()}`
const map = computed(() => mapOf(props.node))
const setup = computed(() => setupOf(props.node))
const NONE: DraftSetup = { combatants: [] }
/** The board in layers: the encounter's (faded under a diagram), the earlier tiles, then the diagram. */
const layers = computed(() =>
  props.diagram
    ? [
        // Only the tiles the diagram adds to or touches, greyed: what is new is in colour
        { key: 'base', faded: true, map: diagramContext(map.value, props.diagram), setup: NONE },
        // Their tiles and terrain: the tokens they laid have been taken or flipped since
        ...(props.under ?? []).map((m, i) => ({
          key: `under-${i}`,
          faded: true,
          terrainOnly: true,
          map: { ...diagramContext(m, props.diagram!), zones: [] },
          setup: NONE,
        })),
        { key: 'diagram', faded: false, map: props.diagram.map, setup: props.diagram.setup },
      ]
    : [{ key: 'base', faded: false, map: map.value, setup: setup.value }],
)
const size = computed(() =>
  extentOf({
    map: {
      ...map.value,
      tiles: layers.value.flatMap((l) => l.map.tiles),
      tokens: layers.value.flatMap((l) => l.map.tokens),
      zones: layers.value.flatMap((l) => l.map.zones),
    },
    setup: { combatants: layers.value.flatMap((l) => l.setup.combatants) },
  }),
)
const PAD = 30
/** The part shown: x and w of the squares drawn, and of the whole box (as wide as the widest half). */
const frame = computed(() => {
  const from = props.columns?.from ?? size.value.x
  const to = props.columns?.to ?? size.value.width
  const left = from > size.value.x ? 0 : PAD
  const right = to < size.value.width ? 0 : PAD
  const shown = { x: from * S - left, w: (to - from) * S + left + right }
  const box = props.columns ? props.columns.span * S + PAD : shown.w
  // The left half sits at the right of its box, against the cut; the right half at the left
  const x = props.columns && from === size.value.x ? shown.x - (box - shown.w) : shown.x
  return { shown, box: { x, w: box } }
})
const viewBox = computed(() => ({
  x: frame.value.box.x,
  y: size.value.y * S - PAD,
  w: frame.value.box.w,
  h: (size.value.height - size.value.y) * S + 2 * PAD,
}))

const limit = computed(() =>
  props.maxSquare
    ? {
        maxWidth: `${(viewBox.value.w / S) * props.maxSquare}in`,
        maxHeight: `${(viewBox.value.h / S) * props.maxSquare}in`,
        margin: '0 auto',
      }
    : undefined,
)
const nameOf = (name: { en?: string } | Record<string, string> | undefined) =>
  (name as Record<string, string> | undefined)?.en ?? Object.values(name ?? {})[0] ?? ''
/** A name's font size, so that it holds within `squares` squares (at most 15 px). */
const fit = (label: string, squares: number) => Math.min(15, (squares * S * 0.8) / Math.max(1, label.length * 0.55))

function drawn(layer: { key: string; faded: boolean; terrainOnly?: boolean; map: DraftMap; setup: DraftSetup }) {
  const tiles = layer.map.tiles.map((tile, i) => ({
    key: `${tile.ref}-${i}`,
    tile,
    href: lightImage(assetUrl(props.pieces?.tiles[tile.ref]?.image)),
  }))
  // Terrain first, then the round tokens on top (a totem on a Bug Creep stays visible)
  const tokens = layer.map.tokens
    .map((token) => {
      const piece = props.pieces?.tokens[token.type]
      const r = tokenRect(token)
      const round = !!piece && piece.category !== 'terrain'
      return {
        id: token.id,
        r,
        turned: r.h > r.w,
        round,
        href: lightImage(assetUrl(tokenImage(token, piece))),
        frame: round ? undefined : terrainFrame(token.type),
        // A combatant token (a Poppet, a Root) is an opponent: ringed in red as the figures
        ring: (token.color && TOKEN_COLORS[token.color]) || (piece?.category === 'combatant' ? '#b91c1c' : '#f5f5f5'),
        label: nameOf(piece?.name).replace(/\s+\d+\s*[xX]\s*\d+$/, ''),
      }
    })
    .filter((tk) => !layer.terrainOnly || !tk.round)
    .sort((a, b) => Number(a.round) - Number(b.round))
  // The board's black ground: under each tile, and under the terrain laid off them (a passage)
  const ground = [
    ...layer.map.tiles.map((tile) => ({ x: tile.x, y: tile.y, w: TILE, h: TILE })),
    ...tokens.filter((tk) => !tk.round).map((tk) => tk.r),
  ]
  const placed = layer.setup.combatants.flatMap((c, i) => {
    if (!c.at) return []
    // A family, else the figure a card or a scene figure names (its picture, or its family's)
    const figure = typeof c.figure === 'string' ? c.figure : undefined
    const named = nameOfRef(c.ref)
    const family = c.family ?? named
    const piece = [figure, family].map((k) => (k ? props.pieces?.figures[k] : undefined)).find((p) => !!p)
    const n = (piece?.baseSize ?? (family ? props.pieces?.families[family]?.baseSize : undefined)) === '2x2' ? 2 : 1
    // The round portrait of the books' diagrams, else the standee
    const art = figureArt(props.pieces, figure, family)
    const label = nameOf(family ? props.pieces?.families[family]?.name : undefined) || family || figure || '?'
    return [
      {
        key: `c${i}`,
        x: c.at.x,
        y: c.at.y,
        n,
        href: assetUrl(art.image),
        portrait: art.portrait,
        label,
        own: friendlyOf(c),
      },
    ]
  })
  // The adventurers the setup puts on their own square (a starting zone that names them)
  const starters = layer.map.zones.flatMap((z) => {
    const who = typeof z.adventurer === 'string' ? z.adventurer : undefined
    if (z.kind !== START_ZONE || !who) return []
    const art = figureArt(props.pieces, who.toLowerCase())
    return [
      {
        key: `z-${z.id}`,
        x: z.rect.x,
        y: z.rect.y,
        n: 1,
        href: assetUrl(art.image),
        portrait: art.portrait,
        label: who,
        own: true,
      },
    ]
  })
  // Two cards on one figure (a rider and its mount) show it once
  const same = (a: { x: number; y: number; href?: string }, b: { x: number; y: number; href?: string }) =>
    a.x === b.x && a.y === b.y && !!a.href && a.href === b.href
  const figures = [...placed, ...starters].filter(
    (f, i, all) => all.findIndex((o) => same(o, f)) === -1 || all.findIndex((o) => same(o, f)) === i,
  )
  // The currents: an arrowed line along each lane of their area (one square wide), the way they flow, as in
  // the books. A lane that runs into another current's square reaches into it, so that the river reads
  // as one stream where it turns (the arrow of one ends on a square the next one crosses).
  type Current = {
    rect?: { x: number; y: number; w: number; h: number }
    tile?: string
    direction?: string
    strength?: number
    /** Its arrows are printed on the tiles or the water tokens: nothing to draw over them. */
    printed?: boolean
  }
  const areas = ((layer.map.currents ?? []) as Current[]).flatMap((c) => {
    if (c.printed) return []
    const tile = layer.map.tiles.find((t) => t.ref === c.tile)
    const area = c.rect ?? (tile && { x: tile.x, y: tile.y, w: TILE, h: TILE })
    return area && FLOW[c.direction ?? ''] !== undefined
      ? [{ area, direction: c.direction!, rapid: (c.strength ?? 1) > 1 }]
      : []
  })
  const inCurrent = (x: number, y: number, self: number) =>
    areas.some((a, i) => i !== self && x >= a.area.x && x < a.area.x + a.area.w && y >= a.area.y && y < a.area.y + a.area.h)
  const currents = areas.flatMap(({ area, direction, rapid }, i) => {
    const angle = FLOW[direction]!
    const across = angle % 180 === 0
    const [dx, dy] = STEP[direction]!
    const lanes = across ? area.h : area.w
    return Array.from({ length: lanes }, (_, lane) => {
      const length = across ? area.w : area.h
      // The square just downstream of the lane's end
      const endX = across ? (dx > 0 ? area.x + area.w : area.x - 1) : area.x + lane
      const endY = across ? area.y + lane : dy > 0 ? area.y + area.h : area.y - 1
      const reach = inCurrent(endX, endY, i) ? 0.5 : 0
      const cx = across ? area.x + area.w / 2 + (dx * reach) / 2 : area.x + lane + 0.5
      const cy = across ? area.y + lane + 0.5 : area.y + area.h / 2 + (dy * reach) / 2
      return { key: `${i}-${lane}`, x: cx, y: cy, angle, length: length + reach, rapid }
    })
  })
  // Elevation: a dotted line between two squares of the board of different levels, as the books draw it
  const levels = new Map<string, number>()
  for (const tile of layer.map.tiles) {
    const piece = props.pieces?.tiles[tile.ref]
    if (tile.rotation == null || !piece?.elevation) continue
    printedElevation({ x: tile.x, y: tile.y, rotation: tile.rotation, elevation: piece.elevation }).forEach((v, k) =>
      levels.set(k, v),
    )
  }
  type Raised = { level: number; rect?: { x: number; y: number; w: number; h: number } }
  for (const e of (layer.map.elevation ?? []) as Raised[]) {
    if (!e.rect) continue
    for (let x = e.rect.x; x < e.rect.x + e.rect.w; x++)
      for (let y = e.rect.y; y < e.rect.y + e.rect.h; y++) levels.set(`${x},${y}`, e.level)
  }
  const onBoard = new Set(
    layer.map.tiles.flatMap((t) =>
      Array.from({ length: TILE * TILE }, (_, i) => `${t.x + (i % TILE)},${t.y + Math.floor(i / TILE)}`),
    ),
  )
  // Only between two squares whose level is known (printed or set by the scenario), as the books do: a tile with
  // no Elevation printed next to a raised one gets no line
  const differ = (a: string, b: string) =>
    onBoard.has(b) && levels.has(a) && levels.has(b) && levels.get(a) !== levels.get(b)
  const ledges: { key: string; x1: number; y1: number; x2: number; y2: number }[] = []
  for (const k of onBoard) {
    const [x, y] = k.split(',').map(Number) as [number, number]
    if (differ(k, `${x + 1},${y}`)) ledges.push({ key: `v${k}`, x1: x + 1, y1: y, x2: x + 1, y2: y + 1 })
    if (differ(k, `${x},${y + 1}`)) ledges.push({ key: `h${k}`, x1: x, y1: y + 1, x2: x + 1, y2: y + 1 })
  }
  // The starting zones over the terrain they lie on (a start drawn on water), under the round tokens
  const zones = layer.map.zones.filter((z) => z.kind !== START_ZONE || typeof z.adventurer !== 'string')
  return {
    key: layer.key,
    faded: layer.faded,
    ground,
    tiles,
    zones,
    terrain: tokens.filter((tk) => !tk.round),
    tokens: tokens.filter((tk) => tk.round),
    figures,
    currents,
    ledges,
  }
}
/** A line from end to end of a current's lane (centred, pointing +x), an arrow head at the downstream end. */
function trail(length: number): string {
  const half = length / 2 - 12
  return `M ${-half} 0 L ${half} 0 M ${half - 26} -20 L ${half} 0 L ${half - 26} 20`
}
/** Starting squares the GM fills later (Wild Combat: the party arrives in round 2), not at the setup. */
const LATE_START = 'lateStart'
const FLOW: Record<string, number> = { east: 0, south: 90, west: 180, north: 270 }
const STEP: Record<string, [number, number]> = { east: [1, 0], south: [0, 1], west: [-1, 0], north: [0, -1] }
/** On the adventurers' side: a Command card (an ally), or a figure of the players' camp. */
function friendlyOf(c: { ref?: unknown; side?: unknown }): boolean {
  if (c.side === 'players') return true
  if (typeof c.ref !== 'string') return false
  if (c.ref.startsWith('figure:')) {
    const id = c.ref.slice('figure:'.length)
    const figures = (props.node as { figures?: { id: string; side?: string }[] }).figures ?? []
    return figures.find((f) => f.id === id)?.side === 'players'
  }
  // A Command card, or one of its variants ("padric-command-padric-2": Padric without his shotgun)
  return /-command(-|$)/.test(c.ref)
}
/**
 * The figure a placement's card names: "um1:combatant/brea-command", "…/padric-command-padric-2" (a variant of
 * the Command card) and "figure:ursy" give brea, padric and ursy.
 */
const TIER = /-(mundane|common|uncommon|rare|epic|legendary|intelligent)$|-command(-.*)?$/
function nameOfRef(ref: unknown): string | undefined {
  if (typeof ref !== 'string' || !ref) return undefined
  const id = ref.startsWith('figure:') ? ref.slice('figure:'.length) : (ref.split('/').pop() ?? '')
  return id.replace(TIER, '') || undefined
}
const drawing = computed(() => layers.value.map(drawn))
</script>

<template>
  <svg
    class="print-map"
    :viewBox="`${viewBox.x} ${viewBox.y} ${viewBox.w} ${viewBox.h}`"
    :preserveAspectRatio="columns ? (columns.from === size.x ? 'xMaxYMid meet' : 'xMinYMid meet') : 'xMidYMid meet'"
    role="img"
    :style="limit"
    :aria-label="t('workshop.print.map')"
  >
    <defs>
      <clipPath :id="clipId" clipPathUnits="objectBoundingBox">
        <circle cx="0.5" cy="0.5" r="0.5" />
      </clipPath>
      <clipPath :id="`${clipId}-frame`">
        <rect :x="frame.shown.x" :y="viewBox.y" :width="frame.shown.w" :height="viewBox.h" />
      </clipPath>
    </defs>
    <g :clip-path="`url(#${clipId}-frame)`">
      <g v-for="layer in drawing" :key="layer.key" :class="['layer', { faded: layer.faded }]">
        <rect
          v-for="(r, i) in layer.ground"
          :key="`ground-${i}`"
          class="ground"
          :x="r.x * S - BORDER"
          :y="r.y * S - BORDER"
          :width="r.w * S + 2 * BORDER"
          :height="r.h * S + 2 * BORDER"
        />
        <g v-for="{ key, tile, href } in layer.tiles" :key="key">
          <image
            v-if="href"
            :href="href"
            :x="tile.x * S"
            :y="tile.y * S"
            :width="TILE * S"
            :height="TILE * S"
            preserveAspectRatio="none"
            :transform="`rotate(${tile.rotation ?? 0} ${(tile.x + TILE / 2) * S} ${(tile.y + TILE / 2) * S})`"
          />
          <rect :x="tile.x * S" :y="tile.y * S" :width="TILE * S" :height="TILE * S" class="edge" />
          <!-- A tile the encounter does not play on (the board kept from the one before), greyed as the books print it -->
          <template v-if="tile.masked">
            <rect :x="tile.x * S" :y="tile.y * S" :width="TILE * S" :height="TILE * S" class="tint" />
            <rect :x="tile.x * S" :y="tile.y * S" :width="TILE * S" :height="TILE * S" class="veil" />
          </template>
        </g>
        <g v-for="token in layer.terrain" :key="token.id">
          <image
            v-if="token.href"
            :href="token.href"
            :x="(token.r.x + token.r.w / 2 - (token.turned ? token.r.h : token.r.w) / 2) * S + 6"
            :y="(token.r.y + token.r.h / 2 - (token.turned ? token.r.w : token.r.h) / 2) * S + 6"
            :width="(token.turned ? token.r.h : token.r.w) * S - 12"
            :height="(token.turned ? token.r.w : token.r.h) * S - 12"
            preserveAspectRatio="none"
            :clip-path="token.round ? `url(#${clipId})` : undefined"
            :transform="
              token.turned
                ? `rotate(90 ${(token.r.x + token.r.w / 2) * S} ${(token.r.y + token.r.h / 2) * S})`
                : undefined
            "
          />
          <!-- No picture: the colour of a round token, a dark square for terrain, and the name -->
          <circle
            v-if="!token.href && token.round"
            class="blank"
            :cx="(token.r.x + token.r.w / 2) * S"
            :cy="(token.r.y + token.r.h / 2) * S"
            :r="token.r.w * S * 0.44"
            :style="{ fill: token.ring }"
          />
          <rect
            v-if="!token.href && !token.round"
            class="blank"
            :x="token.r.x * S + 6"
            :y="token.r.y * S + 6"
            :width="token.r.w * S - 12"
            :height="token.r.h * S - 12"
            :style="{ fill: token.frame ?? '#555' }"
          />
          <!-- A framed terrain is told by its frame (and the setup list); a round token by its name -->
          <text
            v-if="!token.href && !token.frame"
            class="name"
            :x="(token.r.x + token.r.w / 2) * S"
            :y="(token.r.y + token.r.h / 2) * S"
            :style="{ fontSize: `${fit(token.label, token.r.w)}px` }"
          >
            {{ token.label }}
          </text>
          <rect
            v-if="token.frame"
            class="frame"
            :x="token.r.x * S + 5"
            :y="token.r.y * S + 5"
            :width="token.r.w * S - 10"
            :height="token.r.h * S - 10"
            :style="{ stroke: token.frame }"
          />
          <circle
            v-if="token.round"
            class="token-ring"
            :cx="(token.r.x + token.r.w / 2) * S"
            :cy="(token.r.y + token.r.h / 2) * S"
            :r="token.r.w * S * 0.44"
            :style="{ stroke: token.ring }"
          />
        </g>
        <!-- A late start (the party arrives in round 2) is drawn as a starting zone -->
        <g
          v-for="zone in layer.zones"
          :key="zone.id"
          :class="['zone', zone.kind === LATE_START ? START_ZONE : zone.kind]"
        >
          <rect
            :x="zone.rect.x * S + 4"
            :y="zone.rect.y * S + 4"
            :width="zone.rect.w * S - 8"
            :height="zone.rect.h * S - 8"
          />
          <text
            v-if="zone.kind === START_ZONE || zone.kind === LATE_START"
            :x="(zone.rect.x + zone.rect.w / 2) * S"
            :y="(zone.rect.y + zone.rect.h / 2) * S"
            :transform="
              zone.rect.h > zone.rect.w
                ? `rotate(-90 ${(zone.rect.x + zone.rect.w / 2) * S} ${(zone.rect.y + zone.rect.h / 2) * S})`
                : undefined
            "
          >
            <!-- A one-square start is too small for the word: the books print an S -->
            {{ zone.rect.w * zone.rect.h === 1 ? 'S' : t('workshop.print.start') }}
          </text>
        </g>
        <line
          v-for="l in layer.ledges"
          :key="l.key"
          class="ledge"
          :x1="l.x1 * S"
          :y1="l.y1 * S"
          :x2="l.x2 * S"
          :y2="l.y2 * S"
        />
        <!-- Currents over the terrain and the zones, under the round tokens and the figures -->
        <g
          v-for="c in layer.currents"
          :key="`current-${c.key}`"
          class="current"
          :transform="`translate(${c.x * S} ${c.y * S}) rotate(${c.angle})`"
        >
          <path class="trail-under" :d="trail(c.length * S)" />
          <path :class="['trail', { rapid: c.rapid }]" :d="trail(c.length * S)" />
        </g>
        <g v-for="token in layer.tokens" :key="token.id">
          <image
            v-if="token.href"
            :href="token.href"
            :x="(token.r.x + token.r.w / 2 - (token.turned ? token.r.h : token.r.w) / 2) * S + 6"
            :y="(token.r.y + token.r.h / 2 - (token.turned ? token.r.w : token.r.h) / 2) * S + 6"
            :width="(token.turned ? token.r.h : token.r.w) * S - 12"
            :height="(token.turned ? token.r.w : token.r.h) * S - 12"
            preserveAspectRatio="none"
            :clip-path="token.round ? `url(#${clipId})` : undefined"
            :transform="
              token.turned
                ? `rotate(90 ${(token.r.x + token.r.w / 2) * S} ${(token.r.y + token.r.h / 2) * S})`
                : undefined
            "
          />
          <!-- No picture: the colour of a round token, a dark square for terrain, and the name -->
          <circle
            v-if="!token.href && token.round"
            class="blank"
            :cx="(token.r.x + token.r.w / 2) * S"
            :cy="(token.r.y + token.r.h / 2) * S"
            :r="token.r.w * S * 0.44"
            :style="{ fill: token.ring }"
          />
          <rect
            v-if="!token.href && !token.round"
            class="blank"
            :x="token.r.x * S + 6"
            :y="token.r.y * S + 6"
            :width="token.r.w * S - 12"
            :height="token.r.h * S - 12"
            :style="{ fill: token.frame ?? '#555' }"
          />
          <!-- A framed terrain is told by its frame (and the setup list); a round token by its name -->
          <text
            v-if="!token.href && !token.frame"
            class="name"
            :x="(token.r.x + token.r.w / 2) * S"
            :y="(token.r.y + token.r.h / 2) * S"
            :style="{ fontSize: `${fit(token.label, token.r.w)}px` }"
          >
            {{ token.label }}
          </text>
          <rect
            v-if="token.frame"
            class="frame"
            :x="token.r.x * S + 5"
            :y="token.r.y * S + 5"
            :width="token.r.w * S - 10"
            :height="token.r.h * S - 10"
            :style="{ stroke: token.frame }"
          />
          <circle
            v-if="token.round"
            class="token-ring"
            :cx="(token.r.x + token.r.w / 2) * S"
            :cy="(token.r.y + token.r.h / 2) * S"
            :r="token.r.w * S * 0.44"
            :style="{ stroke: token.ring }"
          />
        </g>
        <g v-for="f in layer.figures" :key="f.key" :class="{ own: f.own }">
          <circle class="base" :cx="(f.x + f.n / 2) * S" :cy="(f.y + f.n / 2) * S" :r="f.n * S * 0.44" />
          <image
            v-if="f.href"
            :href="f.href"
            :x="(f.x + f.n * 0.06) * S"
            :y="(f.y + f.n * 0.06) * S"
            :width="f.n * S * 0.88"
            :height="f.n * S * 0.88"
            :preserveAspectRatio="f.portrait ? 'xMidYMid slice' : 'xMinYMid slice'"
            :clip-path="`url(#${clipId})`"
          />
          <text
            v-if="!f.href"
            class="name"
            :x="(f.x + f.n / 2) * S"
            :y="(f.y + f.n / 2) * S"
            :style="{ fontSize: `${fit(f.label, f.n)}px` }"
          >
            {{ f.label }}
          </text>
          <circle class="ring" :cx="(f.x + f.n / 2) * S" :cy="(f.y + f.n / 2) * S" :r="f.n * S * 0.44" />
        </g>
        <!-- Greyed by blending a sepia over it, then a pale veil: blend modes stay vector in the PDF,
             where a CSS filter turned every faded board into a large picture (MBs a page) -->
        <template v-if="layer.faded">
          <rect
            v-for="(r, i) in layer.ground"
            :key="`tint-${i}`"
            class="tint"
            :x="r.x * S - BORDER"
            :y="r.y * S - BORDER"
            :width="r.w * S + 2 * BORDER"
            :height="r.h * S + 2 * BORDER"
          />
          <rect
            v-for="(r, i) in layer.ground"
            :key="`veil-${i}`"
            class="veil"
            :x="r.x * S - BORDER"
            :y="r.y * S - BORDER"
            :width="r.w * S + 2 * BORDER"
            :height="r.h * S + 2 * BORDER"
          />
        </template>
      </g>
    </g>
  </svg>
</template>

<style scoped>
.print-map {
  display: block;
  width: 100%;
  height: 100%;
}
/* The board's black edge; the page shows around it (an L-shaped board, a passage between tiles) */
.ground {
  fill: #0b0b0b;
}
/* What is already on the table under a diagram, as the books print it: greyed, only the new in colour.
   The layer is its own group so that the blend only reaches what is under it. */
.faded,
.layer {
  isolation: isolate;
}
.tint {
  fill: #8c7a5e;
  mix-blend-mode: color;
}
.veil {
  fill: #e9dcc3;
  opacity: 0.35;
}
.edge {
  fill: none;
  stroke: #000;
  stroke-width: 6;
}
.zone rect {
  fill: none;
  stroke: #60a5fa;
  stroke-width: 8;
  stroke-dasharray: 18 10;
}
/* The starting zone as the books draw it: darkened, framed in cyan */
.zone.startingZone rect {
  fill: rgb(0 0 0 / 0.55);
  stroke: #3fb6d8;
  stroke-dasharray: none;
}
.zone text {
  fill: #fff;
  font-family: var(--print-title-font);
  font-size: 40px;
  font-weight: 700;
  text-anchor: middle;
  dominant-baseline: middle;
  font-variant: small-caps;
  paint-order: stroke;
  stroke: #000;
  stroke-width: 6px;
}
.token-ring {
  fill: none;
  stroke-width: 7;
}
/* The frame of a terrain token, as the books draw it */
.frame {
  fill: none;
  stroke-width: 8;
  rx: 6;
}
.blank {
  fill-opacity: 0.3;
}
.name {
  fill: #fff;
  font-family: var(--print-body-font);
  font-size: 15px;
  font-weight: 700;
  text-anchor: middle;
  dominant-baseline: middle;
  paint-order: stroke;
  stroke: #000;
  stroke-width: 4px;
}
.base {
  fill: #e5e5e5;
}
.ring {
  fill: none;
  stroke: #b91c1c;
  stroke-width: 8;
}
/* The books' colours: the adventurers' side (adventurers, allies) in green, the opponents in red */
.own .ring {
  stroke: #4caf3e;
}
/* The edge between two Elevations: a dotted line, as the books draw it */
.ledge {
  stroke: #fff;
  stroke-width: 6;
  stroke-dasharray: 4 10;
  stroke-linecap: round;
}
/* A current as the books draw it: a thin arrowed line along each row, blue when slow, green when rapid */
.current .trail {
  fill: none;
  stroke: #4aa8f0;
  stroke-width: 7;
  stroke-linecap: round;
  stroke-linejoin: round;
  paint-order: stroke;
}
.current .trail-under {
  fill: none;
  stroke: rgb(0 0 0 / 0.55);
  stroke-width: 13;
  stroke-linecap: round;
  stroke-linejoin: round;
}
.current .trail.rapid {
  stroke: #b6d84a;
}
</style>
