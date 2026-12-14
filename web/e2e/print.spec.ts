import { readFileSync } from 'node:fs'
import { expect, test } from '@playwright/test'

test('a GM prints Blight of Rhamsted: the booklet, an encounter page, the cards, and a PDF to download', async ({
  page,
}) => {
  await page.goto('/workshop')
  await page.getByRole('button', { name: 'Imprimer Blight of Rhamsted' }).click()
  await expect(page).toHaveURL(/\/workshop\/print\?scenario=/)

  // The booklet: the cover, then each step numbered: the opening scene, then one page per encounter
  await expect(page.getByRole('heading', { name: 'Blight of Rhamsted', level: 1 })).toBeVisible()
  await expect(page.getByRole('article', { name: 'Page de La Blighted Terror' })).toBeVisible()
  const encounter = page.getByRole('article', { name: 'Page de À la recherche du repaire' })
  await expect(encounter).toBeVisible()
  // …then the diagrams A, B and C, a page each, under their green header
  await expect(page.getByRole('article', { name: /^Page de / })).toHaveCount(4 + 3)
  const diagram = page.getByRole('article', { name: 'Page de Diagramme C' })
  await expect(diagram.getByRole('heading', { name: 'Diagramme C' })).toBeVisible()
  await expect(diagram.getByText('Mise en place')).toBeVisible()
  await expect(diagram.locator('.faded').first()).toBeAttached()
  await expect(encounter.getByRole('img', { name: 'Diagramme de la rencontre' }).locator('image').first()).toBeVisible()
  await expect(encounter.getByText('Mise en place')).toBeVisible()
  await expect(encounter.getByText('UM35, UM47, UM53, UM55, UM59')).toBeVisible()
  await encounter.screenshot({ path: test.info().outputPath('encounter-page.png') })
  // Page numbers, as in the books: the rewards send to a page, and the booklet is marked paged for the PDF
  await expect(page.getByText(/^Suite : .+, p\. \d+$/).first()).toBeVisible()
  await expect(page.locator('.sheets[data-paged]')).toHaveCount(1)

  // The PDF made by the API (Edge without a window), downloaded whole
  const [download] = await Promise.all([
    page.waitForEvent('download'),
    page.getByRole('button', { name: 'Télécharger le PDF' }).click(),
  ])
  expect(download.suggestedFilename()).toBe('blight-of-rhamsted.pdf')
  const file = test.info().outputPath('downloaded.pdf')
  await download.saveAs(file)
  expect(readFileSync(file).subarray(0, 5).toString()).toBe('%PDF-')

  // The PDF, as "Save as PDF" makes it
  await page.emulateMedia({ media: 'print' })
  const pdf = await page.pdf({ preferCSSPageSize: true, printBackground: true })
  expect(pdf.subarray(0, 5).toString()).toBe('%PDF-')
  await test.info().attach('blight.pdf', { body: pdf, contentType: 'application/pdf' })
  await page.emulateMedia({ media: 'screen' })

  // One encounter alone, then the cards of the hidden texts
  await page.getByRole('combobox', { name: 'Quoi imprimer' }).click()
  await page.getByRole('option', { name: 'Rencontre · Traverser la rivière' }).click()
  // …with its own diagrams, A and B
  await expect(page.getByRole('article', { name: /^Page de / })).toHaveCount(1 + 2)
  await expect(page.getByRole('article', { name: 'Page de Diagramme B' })).toBeVisible()
  await page.getByRole('combobox', { name: 'Quoi imprimer' }).click()
  await page.getByRole('option', { name: 'Cartes des textes cachés' }).click()
  await expect(page.getByRole('article', { name: /^Carte / }).first()).toBeVisible()
  await page.screenshot({ path: test.info().outputPath('cards.png') })
})
