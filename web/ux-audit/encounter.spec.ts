import { mkdirSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { test, type Locator, type Page } from '@playwright/test'

/**
 * How the GM's screen holds up during a whole encounter, at several screen sizes: an audit, not a test that fails.
 * It plays "La clairière" of the demonstration content as a GM would and writes, per size, a report (report.json)
 * and pictures of the key moments in obj/ux-audit/<size>/.
 *
 *     npm run ux:audit
 *
 * What it measures, at each step: the clicks a turn takes, whether what the GM needs now (the question, the next
 * turn, the selected figure's sheet) is on screen without scrolling, the areas scrolling inside one another, the
 * text cut off, the share of the screen the board gets, English left in French, and the console's errors.
 */
const sizes = [
  { name: 'laptop-1280x800', width: 1280, height: 800 },
  { name: 'desktop-1440x900', width: 1440, height: 900 },
  { name: 'tablet-1024x768', width: 1024, height: 768 },
]

interface Step {
  step: number
  turn: string
  kind: string
  action: string
  clicks: number
  hidden: string[]
  nestedScrollers: number
  clipped: string[]
  boardShare: number
  english: string[]
}

/** Whether an element is wholly in the window and not hidden by a scrolling parent. */
async function onScreen(locator: Locator): Promise<boolean> {
  if (!(await locator.count())) return false
  return locator.first().evaluate((el) => {
    const r = el.getBoundingClientRect()
    if (r.width === 0 || r.height === 0) return false
    if (r.top < 0 || r.bottom > innerHeight + 1 || r.left < 0 || r.right > innerWidth + 1) return false
    for (let p = el.parentElement; p; p = p.parentElement) {
      const style = getComputedStyle(p)
      if (!/(auto|scroll|hidden)/.test(style.overflowY)) continue
      const box = p.getBoundingClientRect()
      if (r.top < box.top - 1 || r.bottom > box.bottom + 1) return false
    }
    return true
  })
}

async function measure(page: Page) {
  return page.evaluate(() => {
    const side = document.querySelector('aside.side') ?? document.body
    const scrollers = [...side.querySelectorAll<HTMLElement>('*')].filter((e) => {
      const s = getComputedStyle(e)
      return /(auto|scroll)/.test(s.overflowY) && e.scrollHeight > e.clientHeight + 2
    })
    const clipped = [...document.querySelectorAll<HTMLElement>('main button, main h2, main h3, main strong')]
      .filter((e) => e.offsetParent && e.scrollWidth > e.clientWidth + 2 && getComputedStyle(e).overflow !== 'visible')
      .map((e) => (e.textContent ?? '').trim().slice(0, 40))
      .filter(Boolean)
    const board = document.querySelector('svg[role=img]')?.getBoundingClientRect()
    const boardShare = board ? Math.round(((board.width * board.height) / (innerWidth * innerHeight)) * 100) : 0
    // English left on a French screen: a few words that French never uses
    const english = [...side.querySelectorAll<HTMLElement>('li, p, span')]
      .filter((e) => e.children.length === 0)
      .map((e) => (e.textContent ?? '').trim())
      .filter((t) => /\b(the|within|towards|nearest|gains|each|opponent)\b/i.test(t))
      .map((t) => t.slice(0, 60))
    return {
      nestedScrollers: scrollers.length,
      clipped: [...new Set(clipped)],
      boardShare,
      english: [...new Set(english)],
    }
  })
}

for (const size of sizes) {
  test(`GM encounter audit (${size.name})`, async ({ page }) => {
    test.setTimeout(240_000)
    await page.setViewportSize({ width: size.width, height: size.height })
    await page.addInitScript(() => localStorage.setItem('taleweaver.language', 'fr'))
    const folder = fileURLToPath(new URL(`../../obj/ux-audit/${size.name}/`, import.meta.url))
    mkdirSync(folder, { recursive: true })
    const errors: string[] = []
    page.on('console', (m) => m.type() === 'error' && errors.push(m.text().slice(0, 160)))
    page.on('pageerror', (e) => errors.push(e.message.slice(0, 160)))
    page.on('response', (r) => r.status() >= 400 && errors.push(`${r.status()} ${new URL(r.url()).pathname}`))

    let clicks = 0
    const click = async (locator: Locator) => {
      await locator.first().click()
      clicks++
    }
    const snap = (name: string) => page.screenshot({ path: `${folder}${name}.png` })
    const steps: Step[] = []
    const problems: string[] = []

    // To the encounter
    await page.goto('/')
    await page.getByRole('button', { name: /^Jouer La clairière/ }).click()
    await page.getByRole('button', { name: 'Préparer le groupe', exact: true }).click()
    await page.getByRole('button', { name: 'Mira' }).click()
    await page.getByRole('button', { name: 'Tobin' }).click()
    await page.getByRole('button', { name: /Partir à l’aventure/ }).click()
    await page.getByRole('button', { name: 'Continuer', exact: true }).click()
    await page.locator('svg[role=img]').first().waitFor()
    await page.waitForTimeout(800)
    await snap('01-setup')
    const setup = await measure(page)
    const start = page.getByRole('button', { name: /Commencer le round 1/ })
    steps.push({
      step: 0,
      turn: 'mise en place',
      kind: 'before',
      action: 'start',
      clicks: 1,
      hidden: (await onScreen(start)) ? [] : ['Commencer le round 1'],
      ...setup,
    })
    await start.click()

    const next = page.locator('button:not([disabled])', { hasText: 'Tour suivant' }).first()
    const turnCard = page.getByRole('region', { name: 'Tour en cours' })
    const shots = new Set<string>()
    let reactionTried = false
    let damageDone = false

    for (let i = 1; i <= 30; i++) {
      await page.waitForTimeout(450)
      if (await page.getByText(/Rencontre (gagnée|perdue)|Continuer/).count()) {
        if (!(await turnCard.count())) break
      }
      if (!(await turnCard.count())) break
      const heading = ((await turnCard.locator('.heading').first().textContent()) ?? '').trim()
      const kind =
        (await turnCard.locator('.heading').first().getAttribute('class'))?.replace('heading', '').trim() ?? ''
      const yes = page.getByRole('button', { name: 'Oui', exact: true })
      const no = page.getByRole('button', { name: 'Non', exact: true })
      const hidden: string[] = []
      let action = ''
      clicks = 0

      // The figure before was told to move: the GM plays it out before the next question
      const pending = turnCard.getByRole('button', { name: /^Déplacer / })
      let moved = 0
      while ((await pending.count()) && moved < 3) {
        if (!shots.has('instructions')) {
          await snap('04-instructions-ia')
          shots.add('instructions')
        }
        await click(pending)
        moved++
        await page.waitForTimeout(300)
      }
      const told = ((await turnCard.textContent()) ?? '').match(/DÉPLACER[^.]*\./g) ?? []
      if (told.length && !moved && !shots.has('move-missing')) {
        await snap('04b-deplacement-sans-bouton')
        shots.add('move-missing')
        problems.push(`instruction de déplacement sans bouton « Déplacer » (${heading})`)
      }

      if (await yes.count()) {
        if (!(await onScreen(yes))) hidden.push('question (Oui/Non)')
        if (!shots.has('question')) {
          await snap('03-question-ia')
          shots.add('question')
        }
        // The suggested answer when there is one, as a GM trusting the board would
        const suggestion =
          (await turnCard
            .getByText(/Suggestion : (Oui|Non)/)
            .first()
            .textContent()
            .catch(() => '')) ?? ''
        await click(/Oui/.test(suggestion) ? yes : no)
        action = (moved ? `${moved} déplacement(s); ` : '') + `réponse ${/Oui/.test(suggestion) ? 'Oui' : 'Non'}`
        const m = await measure(page)
        steps.push({ step: i, turn: heading, kind, action, clicks, hidden, ...m })
        continue
      }

      // Instructions given: carry out the suggested move, then deal damage once, then the next turn
      const move = turnCard.getByRole('button', { name: /^Déplacer / })
      if (await move.count()) {
        if (!shots.has('instructions')) {
          await snap('04-instructions-ia')
          shots.add('instructions')
        }
        if (!(await onScreen(move))) hidden.push('Déplacer (instruction)')
        await click(move)
        action += 'déplacement suggéré; '
      }

      if (kind === 'idle' && !shots.has('idle')) {
        await snap('04c-fin-tour-ennemi')
        shots.add('idle')
      }
      if (kind === 'adventurer' && !shots.has('adventurer')) {
        await snap('05-tour-aventurier')
        shots.add('adventurer')
      }

      if (kind === 'adventurer' && !damageDone) {
        // The players hit an enemy: the GM notes it on its sheet
        const enemy = page.locator('.list li button.row').first()
        if (await enemy.count()) {
          await click(enemy)
          const sheet = page.locator('section.selection')
          await sheet.waitFor({ timeout: 3000 }).catch(() => problems.push('fiche de la figurine absente après clic'))
          if (!(await onScreen(sheet.locator('.damage input')))) hidden.push('saisie des dégâts')
          await sheet.locator('.damage input').fill('3')
          clicks++
          await click(sheet.getByRole('button', { name: 'Infliger' }))
          await page.waitForTimeout(400)
          await snap('06-fiche-ennemi')
          await page.keyboard.press('Escape')
          clicks++
          action += 'dégâts sur un ennemi; '
          damageDone = true
        }
      }

      if (kind === 'adventurer' && !reactionTried) {
        // A reaction: behind the "Plus" menu now
        const more = page.getByRole('button', { name: 'Plus', exact: true })
        if (await more.count()) {
          await click(more)
          await click(page.getByRole('menuitem', { name: /Réaction/ }))
          await page.waitForTimeout(300)
          await snap('07-reaction')
          await page.keyboard.press('Escape')
          action += 'formulaire de réaction ouvert; '
        } else problems.push('bouton « Plus » introuvable pendant un tour d’aventurier')
        reactionTried = true
      }

      if (!(await next.count())) {
        problems.push(`pas de « Tour suivant » actif à l'étape ${i} (${heading})`)
        break
      }
      if (!(await onScreen(next))) hidden.push('Tour suivant')
      await click(next)
      action += 'tour suivant'
      const m = await measure(page)
      steps.push({ step: i, turn: heading, kind, action, clicks, hidden, ...m })
    }

    // The table alone, as on the tablet in the middle
    const tableOnly = page.getByRole('button', { name: /Table seule/ })
    if (await tableOnly.count()) {
      await tableOnly.first().click()
      await page.waitForTimeout(600)
      await snap('08-table-seule')
    }

    const report = {
      size,
      steps,
      problems,
      consoleErrors: [...new Set(errors)],
      summary: {
        turns: steps.length,
        meanClicks: +(steps.reduce((a, s) => a + s.clicks, 0) / Math.max(1, steps.length)).toFixed(1),
        stepsWithHidden: steps.filter((s) => s.hidden.length).length,
        maxNestedScrollers: Math.max(0, ...steps.map((s) => s.nestedScrollers)),
        boardShare: steps.map((s) => s.boardShare),
        english: [...new Set(steps.flatMap((s) => s.english))],
        clipped: [...new Set(steps.flatMap((s) => s.clipped))],
      },
    }
    writeFileSync(`${folder}report.json`, JSON.stringify(report, null, 2))
  })
}
