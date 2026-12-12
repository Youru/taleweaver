import { networkInterfaces } from 'node:os'
import { expect, test, type Page } from '@playwright/test'

const wifi = Object.values(networkInterfaces())
  .flat()
  .some((a) => a?.family === 'IPv4' && !a.internal && /^(10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.)/.test(a.address))

test('the gallery sorts the pictures and keeps the hidden cards away until asked', async ({ page }, info) => {
  await page.goto('/')
  await page.getByRole('link', { name: 'Galerie' }).click()
  const enemies = page.getByRole('button', { name: /^Ennemis/ })
  const open = await enemies.textContent()
  await expect(page.locator('.secret')).toHaveCount(0)
  await enemies.click()
  await page.getByPlaceholder('Chercher un nom').fill('fragor')
  await expect(page.locator('.picture').first()).toBeVisible()
  await page.locator('.picture').first().click()
  await page.getByRole('button', { name: 'Retourner' }).click()
  await expect(page.getByRole('dialog').locator('img')).toHaveJSProperty('complete', true)
  await page.screenshot({ path: info.outputPath('card.png') })
  // Out of a game there is nobody to show it to
  await expect(page.getByRole('button', { name: 'Garder sur les écrans des joueurs' })).toHaveCount(0)
  await page.keyboard.press('Escape')

  await page.getByPlaceholder('Chercher un nom').fill('')
  await page.getByRole('switch').click()
  await expect(enemies).not.toHaveText(open!)
  // Never kept: the next visit hides them again
  await page.reload()
  await expect(enemies).toHaveText(open!)
})

async function pictures(page: Page) {
  await page.getByRole('button', { name: 'Images de la partie' }).click()
  return page.getByRole('dialog', { name: 'Images de la partie' })
}

test('the GM leaves the enemies’ cards on the table’s screen and on the phones', async ({ page, browser }, info) => {
  test.skip(!wifi, 'no private address to come from')
  test.setTimeout(90_000)
  const started = await page.request.post('/api/games', {
    data: { scenario: 'um1:scenario/blight-of-rhamsted', party: ['Nightingale', 'Rook'] },
  })
  const { id: game } = (await started.json()) as { id: string }
  await page.goto(`/games/${game}`)
  await page.getByRole('button', { name: 'Continuer' }).click()
  await page.getByRole('button', { name: 'Commencer le round 1' }).click()

  await page.getByRole('button', { name: 'Choisir les écrans' }).click()
  await page.getByRole('button', { name: 'QR code de la table', exact: true }).click()
  const link = (await page.locator('code.link').textContent())!
  const table = await (await browser.newContext({ viewport: { width: 1920, height: 1080 }, locale: 'fr-FR' })).newPage()
  await table.goto(link)
  await expect(page.locator('code.link')).toHaveCount(0)
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toHaveCount(0)

  const { code } = (await (await page.request.get(`/api/games/${game}/room`)).json()) as { code: string }
  const phone = await (
    await browser.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true, locale: 'fr-FR' })
  ).newPage()
  await phone.goto(`${new URL(link).origin}/join/${code}`)
  await phone.getByRole('textbox').last().fill('Léa')
  await phone.getByRole('button', { name: /Rejoindre/ }).tap()
  await expect(phone).toHaveURL(/\/play\//)

  const dialog = await pictures(page)
  await expect(dialog.locator('.picture').first()).toBeVisible()
  await page.screenshot({ path: info.outputPath('game.png') })
  await dialog.getByRole('button', { name: /Montrer les ennemis en jeu/ }).click()

  const wall = table.locator('.wall img')
  await expect(wall.first()).toBeVisible()
  const count = await wall.count()
  await expect
    .poll(() => wall.evaluateAll((all) => all.every((i) => (i as HTMLImageElement).naturalWidth > 0)))
    .toBe(true)
  await table.screenshot({ path: info.outputPath('table.png') })
  await table.getByRole('button', { name: 'Voir le plateau' }).click()
  await expect(wall).toHaveCount(0)

  await phone.getByRole('button', { name: `Images montrées par le MJ (${count})` }).tap()
  const onPhone = phone.locator('.displayed img')
  await expect(onPhone).toHaveCount(count)
  await expect.poll(() => onPhone.first().evaluate((i) => (i as HTMLImageElement).naturalWidth)).toBeGreaterThan(0)
  await phone.screenshot({ path: info.outputPath('phone.png') })

  // One more picture brings the wall back, and a removed one leaves every screen
  await dialog.getByRole('button', { name: /^Aventuriers/ }).click()
  await dialog
    .getByRole('button', { name: /^Garder sur les écrans des joueurs/ })
    .first()
    .click()
  await expect(wall).toHaveCount(count + 1)
  await table.screenshot({ path: info.outputPath('table-more.png') })
  await dialog.getByRole('button', { name: 'Tout retirer' }).click()
  await expect(wall).toHaveCount(0)
  await expect(phone.locator('.displayed')).toHaveCount(0)
})
