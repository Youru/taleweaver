import { describe, expect, it } from 'vitest'
import { shortcutOf } from './shortcuts'

const press = (key: string, more: object = {}) =>
  shortcutOf({ key, ctrlKey: false, metaKey: false, altKey: false, ...more })

describe('the GM keyboard', () => {
  it('answers, moves on and undoes', () => {
    expect([press('O'), press('y'), press('n'), press('ArrowRight'), press('z', { ctrlKey: true })]).toEqual([
      'yes',
      'yes',
      'no',
      'next',
      'undo',
    ])
    expect(press('3')).toBe('option-3')
  })

  it('leaves the browser its own keys', () => {
    expect(press('n', { ctrlKey: true })).toBeUndefined()
    expect(press('ArrowLeft', { altKey: true })).toBeUndefined()
    expect(press('0')).toBeUndefined()
  })
})
