import { expect, test, type Page } from '@playwright/test'
import { newBlight } from './blight'

async function startBlight(page: Page) {
  await newBlight(page)
  await page.getByRole('button', { name: 'Ajouter Nightingale' }).click()
  await page.getByRole('button', { name: 'Ajouter Rook' }).click()
  await page.getByRole('button', { name: 'Partir à l’aventure' }).click()
  await expect(page).toHaveURL(/\/games\/\w+/)
}

test('a GM starts Blight of Rhamsted, reads the intro and plays the first AI turn', async ({ page }) => {
  await startBlight(page)
  await expect(page.getByRole('heading', { name: 'Blight of Rhamsted' })).toBeVisible()

  await page.getByRole('button', { name: 'Continuer' }).click()
  await expect(page.getByRole('heading', { name: 'À la recherche du repaire' })).toBeVisible()
  await expect(page.getByText('Fragor 3', { exact: true })).toBeVisible()

  await page.getByRole('button', { name: 'Commencer le round 1' }).click()
  await expect(
    page.getByRole('region', { name: 'À la recherche du repaire' }).getByText('Round 1', { exact: true }),
  ).toBeVisible()
  // Next turns until a combatant's AI asks its first condition
  const yes = page.getByRole('button', { name: 'Oui' })
  const next = page.getByRole('button', { name: 'Tour suivant' })
  for (let turn = 0; turn < 8; turn++) {
    // Wait for the last command's answer: either a question, or the next turn can be played
    await expect(async () => expect((await yes.isVisible()) || (await next.isEnabled())).toBe(true)).toPass()
    if (await yes.isVisible()) break
    await next.click()
  }
  // The current turn card shows whose AI it is, with its question
  const turn = page.getByRole('region', { name: 'Tour en cours' })
  await expect(turn.getByText(/^IA de /).first()).toBeVisible()
  await yes.click()
  await page.getByRole('tab', { name: 'Journal' }).click()
  await expect(page.getByText('Réponse : Oui')).toBeVisible()
})

test('the AI helper answers from the table, then shows the target or the move', async ({ page }) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()
  await page.getByRole('button', { name: 'Commencer le round 1' }).click()
  const yes = page.getByRole('button', { name: 'Oui' })
  const next = page.getByRole('button', { name: 'Tour suivant' })
  for (let turn = 0; turn < 8; turn++) {
    await expect(async () => expect((await yes.isVisible()) || (await next.isEnabled())).toBe(true)).toPass()
    if (await yes.isVisible()) break
    await next.click()
  }

  // Questions read from the table come with the board's answer: follow it, turn after turn, until a
  // suggested answer led to a move (a condition the board cannot tell gets "Non").
  const turn = page.getByRole('region', { name: 'Tour en cours' })
  const advice = turn.getByRole('list', { name: 'Suggestions du plateau' })
  const suggestion = turn.getByText(/Suggestion : (Oui|Non) — /)
  const move = advice.getByRole('button', { name: /^Déplacer / })
  let suggested = false
  /** Clicks, then waits for the game the API sends back (the card is redrawn from it). */
  const play = (button: ReturnType<Page['getByRole']>) =>
    Promise.all([
      page.waitForResponse((r) => r.request().method() === 'POST' && r.url().includes('/api/games/')),
      button.click(),
    ])
  for (let step = 0; step < 40; step++) {
    const finish = page.getByRole('button', { name: /^Fin du tour de / })
    await expect(async () =>
      expect((await yes.isVisible()) || (await finish.isVisible()) || (await next.isEnabled())).toBe(true),
    ).toPass()
    if (suggested && (await move.first().isVisible())) break
    // A figure with an action left is over before the next one of its group asks its question
    if (await finish.isVisible()) {
      await finish.click()
      continue
    }
    if (await yes.isVisible()) {
      const hint = (await suggestion.isVisible()) ? await suggestion.textContent() : null
      suggested ||= !!hint
      const answer = /Suggestion : (Oui|Non)/.exec(hint ?? '')?.[1] ?? 'Non'
      await play(page.getByRole('button', { name: answer, exact: true }))
      continue
    }
    if (suggested && (await move.first().isVisible())) break
    await play(next)
  }
  expect(suggested).toBe(true)
  await expect(move.first()).toBeVisible()
  await expect(turn.getByLabel(/^Ligne de vue, terrain et élévation d’après les tuiles/)).toBeVisible()

  // A suggested move is drawn on the table and played in one click
  await expect(page.locator('g.hint rect').first()).toBeVisible()
  await move.first().click()
  await expect(advice.getByText('Déplacé').first()).toBeVisible()
})

test('a GM deals damage, then undoes it', async ({ page }) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()

  // A combatant picked in the list opens its actions under the list
  await page
    .getByRole('button', { name: /Fragor 1/ })
    .first()
    .click()
  await page.getByLabel('Dégâts Fragor 1').fill('5')
  await page.getByRole('button', { name: 'Infliger', exact: true }).click()
  await expect(page.getByText('7 / 12 PV').first()).toBeVisible()

  await page.getByRole('button', { name: 'Annuler la dernière action' }).click()
  await expect(page.getByText('12 / 12 PV').first()).toBeVisible()
  await expect(page.getByText('7 / 12 PV')).toHaveCount(0)

  // An Effect from the rules' list, with its text; then one typed for the scenario
  const selection = page.getByRole('region', { name: 'Sélection : Fragor 1' })
  await selection.getByRole('combobox', { name: 'Effet' }).press('ArrowDown')
  await page.getByRole('option', { name: /Poison/ }).click()
  const poison = selection.getByLabel('Retirer poison')
  await expect(poison).toBeVisible()
  await expect(poison).toHaveAttribute('title', /VIOLET/)
  await expect(poison).toContainText('Poison')
  await selection.getByRole('combobox', { name: 'Effet' }).fill('Enraciné')
  await selection.getByRole('combobox', { name: 'Effet' }).press('Enter')
  await expect(selection.getByText('enraciné', { exact: true })).toBeVisible()
  await expect(selection.getByLabel('Retirer enraciné')).toBeVisible()
})

test('a GM sees the setup on the table and activates a totem from it', async ({ page }) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()

  const board = page.getByRole('img', { name: 'Plateau : À la recherche du repaire' })
  await expect(board).toBeVisible()
  // The 5 tiles are drawn from the local images
  const tiles = board.locator('g.tile image')
  await expect(tiles).toHaveCount(5)
  expect(await tiles.first().evaluate((img) => img.getAttribute('href'))).toBe('/api/assets/act1/tiles/um47.jpg')
  const loaded = await page.request.get('/api/assets/act1/tiles/um47.jpg')
  // WebP of the same name in the packaged app
  expect(loaded.headers()['content-type']).toMatch(/^image\/(jpeg|webp)$/)
  // 6 combatants, and the 2 adventurers in the starting zone
  await expect(board.locator('g.figure.combatant')).toHaveCount(6)
  await expect(board.locator('g.figure.adventurer')).toHaveCount(2)

  await board.getByRole('button', { name: 'Jeton Totem bleu' }).click()
  await page.getByRole('button', { name: 'Activer' }).click()
  // The Earth Loa spawns on the totem; the 2 Gevaudan are for the GM to place
  await expect(page.getByText('Loa de terre 2', { exact: true })).toBeVisible()
  await expect(board.locator('g.figure.combatant')).toHaveCount(7)
  // Those that just appeared are never kept secret: listed, and offered to place at once
  await expect(page.getByRole('button', { name: 'Gevaudan grisonnant 1', exact: true })).toBeVisible()
  await expect(page.getByRole('tabpanel', { name: 'Combattants' })).toContainText('Gevaudan')
  await expect(board.getByRole('button', { name: 'Jeton Totem bleu' })).toHaveCount(0)
})

test('a GM moves figures on the table, by dragging or by tapping a square', async ({ page }) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()
  const board = page.getByRole('img', { name: 'Plateau : À la recherche du repaire' })
  const fragor = board.getByRole('button', { name: 'Figurine Fragor 1' })
  await expect(fragor).toBeVisible()
  const before = await fragor.boundingBox()

  // Drag one square to the west (squares are a sixth of a tile)
  const tile = (await board.locator('g.tile image').first().boundingBox())!
  const square = tile.width / 6
  await page.mouse.move(before!.x + before!.width / 2, before!.y + before!.height / 2)
  await page.mouse.down()
  await page.mouse.move(before!.x + before!.width / 2 - square / 2, before!.y + before!.height / 2, { steps: 4 })
  await page.mouse.move(before!.x + before!.width / 2 - square, before!.y + before!.height / 2, { steps: 4 })
  await page.mouse.up()
  await expect.poll(async () => (await fragor.boundingBox())!.x).toBeLessThan(before!.x - square / 2)

  // Select Rook, then tap a square: Rook goes there
  const rook = board.getByRole('button', { name: 'Figurine Rook' })
  await rook.click()
  await expect(page.getByRole('region', { name: 'Sélection : Rook' })).toBeVisible()
  await page.mouse.click(tile.x + square * 2.5, tile.y + square * 2.5)
  await expect
    .poll(async () => {
      const box = (await rook.boundingBox())!
      return [
        Math.floor((box.x + box.width / 2 - tile.x) / square),
        Math.floor((box.y + box.height / 2 - tile.y) / square),
      ]
    })
    .toEqual([2, 2])

  // Moves are commands: undo puts Rook back
  await page.getByRole('button', { name: 'Annuler la dernière action' }).click()
  await expect.poll(async () => (await rook.boundingBox())!.x).toBeGreaterThan(tile.x + square * 6)
})

test('a GM drags a figure from "to place" onto the board', async ({ page }) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()
  const board = page.getByRole('img', { name: 'Plateau : À la recherche du repaire' })
  await board.getByRole('button', { name: 'Jeton Totem bleu' }).click()
  await page.getByRole('button', { name: 'Activer' }).click()
  const toPlace = page.getByRole('button', { name: 'Gevaudan grisonnant 1', exact: true })
  await expect(toPlace).toBeVisible()

  const from = (await toPlace.boundingBox())!
  const tile = (await board.locator('g.tile image').nth(2).boundingBox())!
  await page.mouse.move(from.x + from.width / 2, from.y + from.height / 2)
  await page.mouse.down()
  await page.mouse.move(tile.x + tile.width / 2, tile.y + tile.height / 2, { steps: 10 })
  await page.mouse.up()

  await expect(board.getByRole('button', { name: 'Figurine Gevaudan grisonnant 1' })).toBeVisible()
  await expect(toPlace).toHaveCount(0)
})

test('a GM resolves an attack in the duel window by tapping the dice faces, then a spell', async ({ page }) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()
  const board = page.getByRole('img', { name: 'Plateau : À la recherche du repaire' })

  // Fragor 3 is dropped off the tiles (the empty corner of the board): it is no longer a target
  const tile = (await board.locator('g.tile image').first().boundingBox())!
  const square = tile.width / 6
  await board.getByRole('button', { name: 'Figurine Fragor 3' }).click()
  await page.mouse.click(tile.x + square * 15.5, tile.y + square * 9.5)

  // Rook attacks from the table: unarmed (2 purple dice) against the nearest fragor (Defense 11)
  await board.getByRole('button', { name: 'Figurine Rook' }).click()
  await page.getByRole('button', { name: 'Attaquer', exact: true }).click()
  const duel = page.getByRole('dialog')
  await expect(duel.getByRole('combobox', { name: 'Attaquant' })).toHaveText('Rook')
  await expect(duel.getByRole('combobox', { name: 'Cible' })).toHaveText(/^Fragor 2 · /)
  await duel.getByRole('combobox', { name: 'Cible' }).click()
  await expect(page.getByRole('option', { name: /^Fragor 1/ })).toBeVisible()
  await expect(page.getByRole('option', { name: /^Fragor 3/ })).toHaveCount(0)
  await page.getByRole('option', { name: /^Fragor 2/ }).click()
  await expect(duel.getByRole('status', { name: 'Chances' })).toContainText('22')

  // The window hides the table, so it shows the board around the duel: a figure tapped there is the new target
  const minimap = duel.getByRole('img', { name: /^Plateau autour de l’affrontement, cible : Fragor 2/ })
  await expect(minimap).toBeVisible()
  await minimap.getByRole('button', { name: 'Figurine Fragor 1' }).click()
  await expect(duel.getByRole('combobox', { name: 'Cible' })).toHaveText(/^Fragor 1 · /)
  await duel
    .getByRole('img', { name: /cible : Fragor 1/ })
    .getByRole('button', { name: 'Figurine Fragor 2' })
    .click()
  await expect(duel.getByRole('combobox', { name: 'Cible' })).toHaveText(/^Fragor 2 · /)

  // The odds can be hidden for tables that prefer to roll blind
  await duel.getByRole('switch').click()
  await expect(duel.getByRole('status', { name: 'Chances' })).toHaveCount(0)

  // The table rolled a 7 on each die: 14 against 11, hit by 3; Rook has no symbol ability
  await duel.getByRole('radiogroup', { name: 'Dé 1 · Violet' }).getByRole('radio', { name: /^7,/ }).click()
  await duel.getByRole('radiogroup', { name: 'Dé 2 · Violet' }).getByRole('radio', { name: /^7,/ }).click()
  await expect(duel.getByText('Jet 14 contre Défense 11 : touché, écart de 3.')).toBeVisible()
  await duel.getByRole('button', { name: 'Valider : 3 dégâts à Fragor 2' }).click()
  await expect(duel).toBeHidden()
  await board.getByRole('button', { name: 'Figurine Fragor 2' }).click()
  await expect(page.getByText('9 / 12 PV').first()).toBeVisible()

  // A Spell-Like Ability of the fragor (Force 6) against Nightingale's Conviction: 2 + 3 = 5, she fails
  await board.getByRole('button', { name: 'Figurine Fragor 1' }).click()
  await page.getByRole('button', { name: 'Attaquer', exact: true }).click()
  await duel.getByRole('button', { name: 'Sort' }).click()
  await duel.getByRole('radiogroup', { name: /dé 1/ }).getByRole('radio', { name: '2', exact: true }).click()
  await duel.getByRole('radiogroup', { name: /dé 2/ }).getByRole('radio', { name: /^3,/ }).click()
  await expect(duel.getByText('Le sort agit', { exact: true })).toBeVisible()
  await duel.getByRole('spinbutton', { name: 'Dégâts à appliquer' }).fill('2')
  await duel.getByRole('spinbutton', { name: 'Dégâts à appliquer' }).press('Tab')
  await duel.getByRole('button', { name: 'Valider : 2 dégâts à Nightingale' }).click()
  await expect(duel).toBeHidden()
  await expect(page.getByRole('button', { name: /^Nightingale · 10\// })).toBeVisible()
})

test('the table alone follows the game', async ({ page, context }) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()
  const [table] = await Promise.all([
    context.waitForEvent('page'),
    page
      .getByRole('button', { name: 'Table seule' })
      .click()
      .then(() => page.getByRole('menuitem', { name: 'Dans une autre fenêtre' }).click()),
  ])

  await expect(table.getByRole('img', { name: 'Plateau : À la recherche du repaire' })).toBeVisible()
  await page.getByRole('button', { name: 'Commencer le round 1' }).click()
  await expect(table.getByText('Round 1', { exact: true })).toBeVisible()
})

test('a GM puts the table in full screen, then leaves it', async ({ page }) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()
  await expect(page.getByRole('img', { name: 'Plateau : À la recherche du repaire' })).toBeVisible()

  await page.getByRole('button', { name: 'Table seule' }).click()
  await page.getByRole('menuitem', { name: 'En plein écran ici' }).click()
  await expect.poll(() => page.evaluate(() => !!document.fullscreenElement)).toBe(true)
  await expect(page.getByRole('button', { name: 'Combattants à placer' })).toHaveCount(0)
  await expect(page.getByRole('img', { name: 'Plateau : À la recherche du repaire' })).toBeVisible()

  await page.getByRole('button', { name: 'Quitter le plein écran' }).click()
  await expect.poll(() => page.evaluate(() => document.fullscreenElement)).toBeNull()
})

test('the home page lists the saved game, which can be deleted', async ({ page }) => {
  await startBlight(page)
  await page.getByRole('link', { name: 'Taleweaver' }).click()

  const saved = page.getByRole('listitem').filter({ hasText: 'Nightingale, Rook' }).first()
  await expect(saved).toBeVisible()
  const before = await page.getByRole('button', { name: 'Reprendre' }).count()
  await saved.getByRole('button', { name: 'Supprimer' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Supprimer' }).click()
  await expect(page.getByRole('button', { name: 'Reprendre' })).toHaveCount(before - 1)
})

test('the movement range stays measured from where the figure began its turn', async ({ page }) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()
  await page
    .getByRole('button', { name: /Commencer le round/ })
    .first()
    .click()
  const board = page.getByRole('img', { name: 'Plateau : À la recherche du repaire' })
  await board.getByRole('button', { name: 'Figurine Rook' }).click()
  const squares = board.locator('g.reach rect')
  const reach = () => squares.evaluateAll((l) => l.map((r) => `${r.getAttribute('x')},${r.getAttribute('y')}`).sort())
  await expect(squares.first()).toBeVisible()
  const before = await reach()

  const target = (await squares.nth(3).boundingBox())!
  await page.mouse.click(target.x + target.width / 2, target.y + target.height / 2)
  await expect(page.getByText('Compté depuis la case de début de tour')).toBeVisible()
  expect(await reach()).toEqual(before)
  await expect(page.locator('.move-preview .p-inputnumber input').first()).toBeDisabled()
})

test('an action paid by mistake gives its SP back from its own button, and "+2 spaces" widens the range', async ({
  page,
}) => {
  await startBlight(page)
  await page.getByRole('button', { name: 'Continuer' }).click()
  await page
    .getByRole('button', { name: /Commencer le round/ })
    .first()
    .click()
  const board = page.getByRole('img', { name: 'Plateau : À la recherche du repaire' })
  await board.getByRole('button', { name: 'Figurine Rook' }).click()
  const selection = page.getByRole('region', { name: 'Sélection : Rook' })
  await expect(selection.getByText('3/5 SP')).toBeVisible()
  const ranged = () => board.locator('g.reach rect').count()
  const before = await ranged()

  await selection.getByRole('button', { name: '+2 cases 1' }).click()
  await expect(selection.getByText('2/5 SP')).toBeVisible()
  await expect(selection.getByRole('button', { name: '+2 cases 1' })).toHaveAttribute('aria-pressed', 'true')
  await expect.poll(ranged).toBeGreaterThan(before)

  await selection.getByRole('button', { name: 'Rendre les SP de « +2 cases »' }).click()
  await expect(selection.getByText('3/5 SP')).toBeVisible()
  await expect(selection.getByRole('button', { name: 'Rendre les SP de « +2 cases »' })).toHaveCount(0)
  await expect.poll(ranged).toBe(before)
})

test('a ranged adventurer shows their Range and rings the enemies they may target', async ({ page }) => {
  await startBlight(page)
  const id = new URL(page.url()).pathname.split('/').pop()!
  const added = await page.request.post(`/api/games/${id}/items`, {
    data: { item: 'ht:item/harpoon-hurler', owner: 'Rook', slot: 'equipped' },
  })
  expect(added.ok()).toBe(true)
  await page.reload()
  await page.getByRole('button', { name: 'Continuer' }).click()
  await page
    .getByRole('button', { name: /Commencer le round/ })
    .first()
    .click()
  const board = page.getByRole('img', { name: 'Plateau : À la recherche du repaire' })
  await board.getByRole('button', { name: 'Figurine Rook' }).click()
  const selection = page.getByRole('region', { name: 'Sélection : Rook' })
  await expect(selection.getByText('Portée 4')).toBeVisible()
  await expect(board.locator('g.figure.in-range')).toHaveCount(0)

  await selection.getByRole('button', { name: 'Entourer les ennemis à portée' }).click()
  await expect(selection.getByText('Depuis sa case actuelle', { exact: false })).toBeVisible()
  const listed = await selection.locator('.targets li').count()
  await expect(board.locator('g.figure.in-range')).toHaveCount(listed)

  await board.getByRole('button', { name: 'Figurine Nightingale' }).click()
  await expect(page.getByRole('region', { name: 'Sélection : Nightingale' }).getByText(/^Portée/)).toHaveCount(0)
})
