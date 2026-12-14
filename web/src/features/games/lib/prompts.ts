import type { Prompt } from '../api/types'

/** A question answered by yes or no, nothing else. */
export function isYesNo(prompt: Prompt | undefined): boolean {
  const ids = prompt?.options.map((o) => o.id)
  return ids?.length === 2 && ids.includes('yes') && ids.includes('no')
}
