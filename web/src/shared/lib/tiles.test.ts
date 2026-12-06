import { describe, expect, it } from 'vitest'
import { footprint, laidImage } from './tiles'
import { rotate } from '@/features/ai/lib/grid'

describe('tiles of any size', () => {
  const sheet = { w: 8, h: 11 }

  it('swaps width and height on a quarter turn', () => {
    expect(footprint({ x: 2, y: 3, rotation: 90 }, sheet)).toEqual({ x: 2, y: 3, w: 11, h: 8 })
    expect(footprint({ x: 2, y: 3, rotation: 180 }, sheet)).toEqual({ x: 2, y: 3, w: 8, h: 11 })
  })

  it('turns a square within the footprint', () => {
    // top-right corner of an 8×11 side, turned clockwise: bottom-right of the 11×8 footprint
    expect(rotate(7, 0, 90, 8, 11)).toEqual({ x: 10, y: 7 })
    expect(rotate(7, 0, 270, 8, 11)).toEqual({ x: 0, y: 0 })
    expect(rotate(0, 0, 180, 8, 11)).toEqual({ x: 7, y: 10 })
  })

  it('draws the picture centred on the footprint', () => {
    const img = laidImage({ x: 0, y: 0, rotation: 90 }, sheet, 10)
    expect(img).toMatchObject({ x: 15, y: -15, width: 80, height: 110, transform: 'rotate(90 55 40)' })
  })
})
