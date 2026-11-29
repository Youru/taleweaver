import { describe, expect, it } from 'vitest'
import { currentLanes, elevationLedges, raise, squaresOf, standsOnToken } from './boardLines'

describe('currentLanes', () => {
  it('reaches half a square into the next current, so the river turns in one stream', () => {
    const lanes = currentLanes(
      [
        { rect: { x: 0, y: 0, w: 2, h: 1 }, direction: 'east', strength: 2 },
        { rect: { x: 2, y: 0, w: 1, h: 3 }, direction: 'south', strength: 1 },
      ],
      () => undefined,
    )

    expect(lanes[0]).toMatchObject({ x: 1.25, y: 0.5, angle: 0, length: 2.5, rapid: true })
    expect(lanes[1]).toMatchObject({ x: 2.5, y: 1.5, angle: 90, length: 3, rapid: false })
  })

  it('takes the colour the book draws it in over its strength', () => {
    const lanes = currentLanes(
      [
        { rect: { x: 0, y: 0, w: 1, h: 1 }, direction: 'east', strength: 3, color: 'blue' },
        { rect: { x: 0, y: 2, w: 1, h: 1 }, direction: 'east', strength: 1, color: 'green' },
      ],
      () => undefined,
    )

    expect(lanes.map((l) => l.rapid)).toEqual([false, true])
  })

  it('draws nothing over a current whose arrows are printed', () => {
    expect(
      currentLanes([{ rect: { x: 0, y: 0, w: 1, h: 1 }, direction: 'east', printed: true }], () => undefined),
    ).toEqual([])
  })
})

describe('elevationLedges', () => {
  it('draws a line only between two squares of known, different levels', () => {
    const levels = new Map<string, number>()
    raise(levels, [
      { level: 3, rect: { x: 0, y: 0, w: 1, h: 2 } },
      { level: 1, rect: { x: 1, y: 0, w: 1, h: 1 } },
    ])

    const ledges = elevationLedges(levels, squaresOf([{ x: 0, y: 0, w: 2, h: 2 }]))

    // (1,1) has no known level: no line between it and (0,1)
    expect(ledges).toEqual([{ key: 'v0,0', x1: 1, y1: 0, x2: 1, y2: 1 }])
  })
})

describe('standsOnToken', () => {
  it('tells a figure on a round token', () => {
    const tokens = [{ x: 2, y: 8, w: 1, h: 1 }]
    expect(standsOnToken({ x: 2, y: 8, n: 1 }, tokens)).toBe(true)
    expect(standsOnToken({ x: 3, y: 8, n: 1 }, tokens)).toBe(false)
  })
})
