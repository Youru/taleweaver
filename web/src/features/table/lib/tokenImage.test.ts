import { describe, expect, it } from 'vitest'
import type { TokenPiece } from '../api/types'
import { isSideways, tokenAngle } from './tokenImage'

const piece = (size?: string): TokenPiece => ({ name: { en: 'Piece' }, category: 'terrain', size })

describe('tokenAngle', () => {
  it('turns a lying token a quarter when it is laid upright', () => {
    expect(tokenAngle({ w: 2, h: 1 }, piece('2x1'))).toBe(0)
    expect(tokenAngle({ w: 1, h: 2 }, piece('2x1'))).toBe(90)
    expect(tokenAngle({ w: 1, h: 2 }, undefined)).toBe(90)
  })

  it('leaves a token whose picture is upright as it is, and turns it when laid sideways', () => {
    expect(tokenAngle({ w: 4, h: 5 }, piece('4x5'))).toBe(0)
    expect(tokenAngle({ w: 5, h: 4 }, piece('4x5'))).toBe(90)
  })

  it('follows the rotation of the map first', () => {
    expect(tokenAngle({ w: 5, h: 4 }, piece('4x5'), 270)).toBe(270)
    expect(tokenAngle({ w: 4, h: 5 }, piece('4x5'), 180)).toBe(180)
    expect([0, 90, 180, 270].map(isSideways)).toEqual([false, true, false, true])
  })
})
