import { footprint, type TileSide } from '@/shared/lib/tiles'
import type { BoardToken, CombatantState, EncounterState } from '@/features/games'
import type { BoardMap, FogArea, ScenarioNode } from '@/features/scenarios'
import { assetUrl } from '@/shared/api/assets'
import type { BoardPieces } from '../api/types'
import { printedElevation } from '@/features/ai'
import {
  currentLanes,
  elevationLedges,
  raise,
  squaresOf,
  standsOnToken,
  type CurrentLane,
  type Ledge,
} from './boardLines'
import { figureArt } from './figureArt'
import { isSideways, tokenAngle, tokenImage } from './tokenImage'

/** Everything the table draws, in squares (x to the east, y to the south). */
export interface BoardLayout {
  /** Left and top edges of the pieces (beyond 0 when diagrams will add tiles north or west). */
  left: number
  top: number
  width: number
  height: number
  tiles: TileShape[]
  zones: AreaShape[]
  /** Dotted lines between two squares of different known levels (printed on the tiles or set by the scenario). */
  ledges: Ledge[]
  /** The level of each square whose Elevation is known ("x,y"), out of the fog: what the AI measures with. */
  levels: Map<string, number>
  /** One arrowed line per lane of each current, as the books draw them. */
  currents: CurrentLane[]
  tokens: TokenShape[]
  figures: FigureShape[]
  /** On the board but without a square: the GM places them (drag, or select then tap a square). */
  unplacedFigures: UnplacedFigure[]
  unplacedTokens: BoardToken[]
}

export interface TileShape {
  key: string
  ref: string
  label: string
  href?: string
  x: number
  y: number
  /** The footprint on the board (width and height swapped by a quarter turn). */
  w: number
  h: number
  /** The side, not rotated, in squares (to draw its picture). */
  side: TileSide
  /** Degrees clockwise; 0 when unknown. */
  rotation: number
  /** The printed terrain of the side (see TilePiece), only when the rotation is known. */
  printed?: string[]
  /** The printed Elevation of the side (digits, as `printed`), only when the rotation is known. */
  elevation?: string[]
  /** Under the fog of war: drawn as fog, everything on it is hidden. */
  hidden?: FogArea
  /** Not played on (a board kept from the encounter before): greyed, as the books print it. */
  masked?: boolean
}

export interface AreaShape {
  key: string
  kind: string
  x: number
  y: number
  w: number
  h: number
  level?: number
}

export interface TokenShape {
  id: string
  key: string
  href?: string
  x: number
  y: number
  w: number
  h: number
  /** How far its picture is turned, in degrees. */
  angle: number
  /** Its picture lies sideways in the footprint (a quarter turn): width and height swapped. */
  turned: boolean
  /** Objectives, totems, exits, loot… are round tokens; terrain pieces are square. */
  round: boolean
  /** Catalogue type ("um1:token/terrain/obstructing-long"), when known. */
  type?: string
}

export type FigureKind = 'combatant' | 'adventurer'

export interface FigureShape {
  /** What the move command names: the combatant's instance, or "adventurer:<name>". */
  id: string
  kind: FigureKind
  /** Combatant instance, or adventurer name. */
  name: string
  card?: string
  label: string
  href?: string
  /** The picture is a round portrait (centred), not a standee (its left part). */
  portrait?: boolean
  x: number
  y: number
  size: number
  acting: boolean
  aggro: boolean
  /** On the adventurers' side (an adventurer, an ally, a figure of the players' camp): ringed in green as in the books. */
  friendly?: boolean
  /** Stands on a round token (an Ancient Pixie on its Objective): drawn smaller, in a corner, so the token shows. */
  onToken?: boolean
}

export interface UnplacedFigure {
  id: string
  kind: FigureKind
  name: string
  /** Its picture and the number printed on its base, as on the board. */
  href?: string
  portrait?: boolean
  label?: string
}

export const adventurerId = (name: string) => `adventurer:${name}`
export const allyId = (id: string) => `ally:${id}`

/** The maps on the table: the encounter's own, then the diagrams placed so far, without the tiles a later one took away. */
export function mapsOnTable(node: ScenarioNode | undefined, encounter: EncounterState): BoardMap[] {
  const diagrams = (node?.diagrams ?? []).filter((d) => encounter.placedDiagrams.includes(d.id))
  const own = encounter.mapCleared ? [] : [node?.map]
  const maps = [...own, ...diagrams.map((d) => d.map)].filter((m): m is BoardMap => !!m)
  return maps.map((map, i) => {
    const gone = new Set(maps.slice(i + 1).flatMap((later) => later.removeTiles ?? []))
    return gone.size ? { ...map, tiles: map.tiles.filter((t) => !gone.has(t.ref)) } : map
  })
}

const covers = (r: { x: number; y: number; w: number; h: number }, x: number, y: number) =>
  x >= r.x && x < r.x + r.w && y >= r.y && y < r.y + r.h

export function boardLayout(
  node: ScenarioNode | undefined,
  encounter: EncounterState,
  pieces: BoardPieces | undefined,
): BoardLayout {
  const maps = mapsOnTable(node, encounter)
  const areas = new Map(maps.flatMap((m) => m.areas ?? []).map((a) => [a.id, a]))
  const revealed = new Set(encounter.revealedAreas ?? [])

  const tiles = new Map<string, TileShape>()
  for (const tile of maps.flatMap((m) => m.tiles)) {
    const piece = pieces?.tiles[tile.ref]
    const side = { w: piece?.w ?? 6, h: piece?.h ?? 6 }
    const key = `${tile.ref}@${tile.x},${tile.y}`
    const area = tile.area ? areas.get(tile.area) : undefined
    tiles.set(key, {
      key,
      ref: tile.ref,
      label: piece?.name ?? tile.ref.split('/').pop() ?? tile.ref,
      href: assetUrl(piece?.image),
      x: tile.x,
      y: tile.y,
      ...(({ w, h }) => ({ w, h }))(footprint(tile, side)),
      side,
      rotation: tile.rotation ?? 0,
      printed: tile.rotation == null ? undefined : piece?.terrain,
      elevation: tile.rotation == null ? undefined : piece?.elevation,
      hidden: area && !revealed.has(area.id) ? area : undefined,
      masked: tile.masked || undefined,
    })
  }
  const fog = [...tiles.values()].filter((t) => t.hidden)
  const underFog = (x: number, y: number) => fog.some((t) => covers(t, x, y))

  const zones = maps.flatMap((m) => m.zones).map((z) => ({ key: z.id, kind: z.kind ?? 'zone', ...z.rect }))
  const currents = currentLanes(
    maps.flatMap((m) => m.currents),
    (ref) => [...tiles.values()].find((t) => t.ref === ref),
  ).filter((lane) => !underFog(Math.floor(lane.x), Math.floor(lane.y)))
  const levels = new Map<string, number>()
  for (const tile of tiles.values())
    if (tile.elevation && !tile.hidden)
      printedElevation({ x: tile.x, y: tile.y, rotation: tile.rotation, elevation: tile.elevation }).forEach((v, k) =>
        levels.set(k, v),
      )
  raise(
    levels,
    maps.flatMap((m) => m.elevation).filter((e) => !underFog(e.rect.x, e.rect.y)),
  )
  const ledges = elevationLedges(levels, squaresOf([...tiles.values()])).filter(
    (l) => !underFog(l.x1 === l.x2 ? l.x1 - 1 : l.x1, l.y1 === l.y2 ? l.y1 - 1 : l.y1) && !underFog(l.x1, l.y1),
  )

  const onBoard = encounter.tokens.filter((t) => !t.removed)
  const tokens = onBoard.flatMap((token): TokenShape[] => {
    if (!token.area || underFog(token.area.x, token.area.y)) return []
    const piece = token.type ? pieces?.tokens[token.type] : undefined
    const image = tokenImage(token, piece)
    const angle = tokenAngle(token.area, piece, token.rotation)
    return [
      {
        id: token.id,
        key: token.key,
        type: token.type ?? undefined,
        href: assetUrl(image),
        ...token.area,
        angle,
        turned: isSideways(angle),
        round: !!piece && piece.category !== 'terrain',
      },
    ]
  })

  const alive = encounter.combatants.filter((c) => !c.defeated)
  const acting = encounter.activation?.figures[0]
  const figurePiece = (...families: (string | undefined)[]) =>
    families.map((f) => (f ? pieces?.figures[f] : undefined)).find((p) => !!p)

  const combatants = alive.flatMap((c): FigureShape[] => {
    if (!c.position || underFog(c.position.x, c.position.y)) return []
    const piece = figurePiece(c.figure, c.family)
    const art = figureArt(pieces, c.figure, c.family)
    return [
      {
        id: c.instance,
        kind: 'combatant',
        name: c.instance,
        card: c.card,
        label: c.number > 0 ? String(c.number) : (c.instance[0] ?? '?').toUpperCase(),
        href: assetUrl(art.image),
        portrait: art.portrait,
        x: c.position.x,
        y: c.position.y,
        size: piece?.baseSize === '2x2' ? 2 : 1,
        acting: c.instance === acting,
        aggro: c.aggro,
        friendly: c.side === 'players',
      },
    ]
  })
  const adventurers = (encounter.adventurers ?? []).flatMap((a): FigureShape[] => {
    if (!a.position) return []
    const art = figureArt(pieces, a.name.toLowerCase())
    return [
      {
        id: adventurerId(a.name),
        kind: 'adventurer',
        name: a.name,
        label: (a.name[0] ?? '?').toUpperCase(),
        href: assetUrl(art.image),
        portrait: art.portrait,
        x: a.position.x,
        y: a.position.y,
        size: 1,
        acting: false,
        aggro: false,
      },
    ]
  })

  const livingAllies = (encounter.allies ?? []).filter((a) => !a.defeated)
  const allyName = (a: { id: string; name: { en?: string } }) => a.name.en ?? a.id
  const allies = livingAllies.flatMap((a): FigureShape[] => {
    if (!a.position || underFog(a.position.x, a.position.y)) return []
    const art = figureArt(pieces, a.figure ?? undefined, a.family)
    const piece = figurePiece(a.figure ?? undefined, a.family)
    return [
      {
        id: allyId(a.id),
        // Always on the adventurers' side (rulebook p. 58)
        kind: 'adventurer',
        name: allyName(a),
        card: a.card,
        label: (allyName(a)[0] ?? '?').toUpperCase(),
        href: assetUrl(art.image),
        portrait: art.portrait,
        x: a.position.x,
        y: a.position.y,
        size: piece?.baseSize === '2x2' ? 2 : 1,
        acting: false,
        aggro: false,
      },
    ]
  })

  const unplacedFigures: UnplacedFigure[] = [
    ...livingAllies
      .filter((a) => !a.position)
      .map((a) => {
        const art = figureArt(pieces, a.figure ?? undefined, a.family)
        return {
          id: allyId(a.id),
          kind: 'adventurer' as const,
          name: allyName(a),
          href: assetUrl(art.image),
          portrait: art.portrait,
        }
      }),
    ...(encounter.adventurers ?? [])
      .filter((a) => !a.position && !a.defeated)
      .map((a) => {
        const art = figureArt(pieces, a.name.toLowerCase())
        return {
          id: adventurerId(a.name),
          kind: 'adventurer' as const,
          name: a.name,
          href: assetUrl(art.image),
          portrait: art.portrait,
        }
      }),
    ...alive
      .filter((c: CombatantState) => !c.position)
      .map((c) => {
        const art = figureArt(pieces, c.figure, c.family)
        return {
          id: c.instance,
          kind: 'combatant' as const,
          name: c.instance,
          href: assetUrl(art.image),
          portrait: art.portrait,
          ...(c.number > 0 ? { label: String(c.number) } : {}),
        }
      }),
  ]

  const roundTokens = tokens.filter((tk) => tk.round)
  const figures = [...combatants, ...adventurers, ...allies].map((f) =>
    standsOnToken({ x: f.x, y: f.y, n: f.size }, roundTokens) ? { ...f, onToken: true } : f,
  )
  const extents = [
    ...tiles.values(),
    ...zones,
    ...tokens,
    ...figures.map((f) => ({ x: f.x, y: f.y, w: f.size, h: f.size })),
  ]
  return {
    left: extents.length ? Math.min(...extents.map((e) => e.x)) : 0,
    top: extents.length ? Math.min(...extents.map((e) => e.y)) : 0,
    width: Math.max(1, ...extents.map((e) => e.x + e.w)),
    height: Math.max(1, ...extents.map((e) => e.y + e.h)),
    tiles: [...tiles.values()],
    zones: zones.filter((z) => !underFog(z.x, z.y)),
    ledges,
    levels,
    currents,
    tokens,
    figures,
    unplacedFigures,
    unplacedTokens: onBoard.filter((t) => !t.area),
  }
}

/** What the GM selected on the table. */
export type Selection = { kind: 'figure'; id: string } | { kind: 'token'; id: string } | { kind: 'area'; id: string }
