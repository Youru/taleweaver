import type { Page } from '@playwright/test'

/**
 * A new game of Blight of Rhamsted, its party still to prepare. Asked of the API: the home page offers a bounty alone
 * only with its Quick Start.
 */
export async function newBlight(page: Page): Promise<string> {
  const response = await page.request.post('/api/games', {
    data: { scenario: 'um1:scenario/blight-of-rhamsted', party: [] },
  })
  const { id } = (await response.json()) as { id: string }
  await page.goto(`/games/${id}`)
  return id
}
