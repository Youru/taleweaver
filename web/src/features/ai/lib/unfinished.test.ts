import { describe, expect, it } from 'vitest'
import type { LogEntry } from '@/features/games'
import type { Advice } from './instructions'
import type { Strike } from './strikes'
import { unfinishedFigures } from './unfinished'

const entry = (instance: string): LogEntry => ({ code: 'aiInstruction', args: { instance } }) as LogEntry
const strike = (e: LogEntry, done: string[]): Strike =>
  ({ id: '1:0', entry: e, figure: e.args!.instance!, done, times: 1 }) as Strike

describe('unfinishedFigures', () => {
  const one = entry('fragor-2')
  const move: Advice = { kind: 'move', from: { x: 0, y: 0 }, to: { x: 4, y: 0 }, cost: 4 }
  const at = (x: number) => () => ({ x, y: 0 })

  it('keeps a figure whose Attack is not resolved', () => {
    expect(unfinishedFigures(new Map(), [strike(one, [])], at(0), 'fragor-3')).toEqual(['fragor-2'])
  })

  it('keeps a figure that is not where its move ends', () => {
    expect(unfinishedFigures(new Map([[one, [move]]]), [strike(one, ['Rook'])], at(0), 'fragor-3')).toEqual([
      'fragor-2',
    ])
  })

  it('lets go a figure that attacked and moved, and the acting one', () => {
    expect(unfinishedFigures(new Map([[one, [move]]]), [strike(one, ['Rook'])], at(4), 'fragor-3')).toEqual([])
    expect(unfinishedFigures(new Map(), [strike(one, [])], at(0), 'fragor-2')).toEqual([])
  })
})
