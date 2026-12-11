<script setup lang="ts">
import { storeOf } from '../lib/storyRound'
import { sideQuestSteps } from '../lib/sideQuests'
import { computed, provide, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { printBlocks, type PrintBlock } from '../lib/printChecks'
import { useRoute, useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Message from 'primevue/message'
import ProgressSpinner from 'primevue/progressspinner'
import Select from 'primevue/select'
import ToggleSwitch from 'primevue/toggleswitch'
import { useBoardPieces } from '@/features/table'
import { useAdventurers, useDisciplines, useItems } from '@/features/catalog'
import type { LocalizedText } from '@/shared/lib/localized'
import { partyOf } from '../lib/party'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { useDraft, usePrintPdf } from '../api/queries'
import type { DraftAction, DraftNode } from '../api/types'
import { nameOf } from '../api/workshopApi'
import DiagramPage from '../components/DiagramPage.vue'
import EncounterPage from '../components/EncounterPage.vue'
import ScenePage from '../components/ScenePage.vue'
import TokenCard from '../components/TokenCard.vue'
import { captionOf, choiceOf, exitsOf } from '../lib/graph'
import { bookletDiagrams, diagramBoard, underOf } from '../lib/diagrams'
import { encounterSheet, readingOrder, setupLines } from '../lib/printable'
import { useEndingLabel } from '../lib/endings'
import { pendingImages } from '../lib/lightImage'
import { OUTSIDE_RANGE, parsePages } from '../lib/pageRange'
import { chapterCaption, chaptersOf } from '../lib/chapters'

/**
 * The scenario on paper: one encounter, the whole booklet (cover, steps numbered §1, §2… in
 * reading order, each encounter on its setup sheet and as many Continued sheets as its texts need), or the cards of the hidden texts. "Download the PDF" has
 * the API make the file (shown once complete); "Print" opens the browser's dialog.
 */
const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const { language } = storeToRefs(usePreferences())
const endingLabel = useEndingLabel()

const scenarioId = computed(() => String(route.query.scenario ?? ''))
const draft = useDraft(scenarioId)
const pieces = useBoardPieces()
const scenario = computed(() => draft.data.value)

type What = 'booklet' | 'encounter' | 'cards'
const what = computed<What>(() => (route.query.node ? 'encounter' : route.query.what === 'cards' ? 'cards' : 'booklet'))
const veiled = ref(route.query.veiled !== '0')
/** In the workshop's preview frame: the sheets alone. */
const embedded = computed(() => route.query.embed === '1')
watch(veiled, (v) => router.replace({ query: { ...route.query, veiled: v ? undefined : '0' } }))

// The booklet of one chapter (campaign folder): its steps only, numbered on their own, so that an act
// is never rendered whole in one tab
const chapter = computed(() =>
  what.value === 'booklet' && typeof route.query.chapter === 'string' ? route.query.chapter : undefined,
)
const chapters = computed(() => (scenario.value ? chaptersOf(scenario.value) : []))
const chapterTitle = (id: string | undefined) =>
  chapterCaption(
    chapters.value.find((c) => c.id === id),
    language.value,
  )
const steps = computed(() => (scenario.value ? readingOrder(scenario.value, chapter.value) : []))
/** A step of another chapter is named with its chapter (its page is in another booklet). */
const stepCaption = (node: DraftNode) =>
  chapter.value && node.chapter !== chapter.value
    ? t('workshop.print.stepInChapter', { step: captionOf(node, language.value), chapter: chapterTitle(node.chapter) })
    : captionOf(node, language.value)

// Part of the booklet ("5-12"): the pages keep the numbers and cross-references of the whole booklet,
// those outside are faded on screen and left out when printing
const pages = ref(typeof route.query.pages === 'string' ? route.query.pages : '')
watch(pages, (v) => router.replace({ query: { ...route.query, pages: v.trim() || undefined } }))
const inRange = computed(() => (what.value === 'booklet' ? parsePages(pages.value) : undefined))
const outside = (page: number | undefined) => !!inRange.value && page !== undefined && !inRange.value(page)
provide(OUTSIDE_RANGE, outside)

// Page numbers of the booklet: the cover is page 1, then every step takes as many sheets as it
// says (an encounter or a scene runs on as many as its text needs)
const sheetsOf = reactive(new Map<string, number>())
const onSheets = (id: string, count: number) => sheetsOf.set(id, count)
const pageStarts = computed(() => {
  const starts = new Map<string, number>()
  let page = 2
  if (newRules.value) {
    starts.set('new-rules', page)
    page += sheetsOf.get('new-rules') ?? 1
  }
  for (const node of steps.value) {
    starts.set(node.id, page)
    page += sheetsOf.get(node.id) ?? 1
  }
  // The diagrams follow the steps, one page each
  for (const d of diagrams.value) starts.set(d.key, page++)
  return starts
})
/** Every step measured: the numbers are final (the PDF scripts wait for this). */
// …and every picture of the maps re-encoded lighter for the PDF (lib/lightImage.ts)
const paged = computed(
  () => steps.value.every((n) => sheetsOf.has(n.id)) && (!newRules.value || sheetsOf.has('new-rules')) && pendingImages.value === 0,
)
const pageOfNode = (id: string) => (what.value === 'booklet' ? pageStarts.value.get(id) : undefined)
const pageOfCaption = (caption: string) => {
  const found = steps.value.find((n) => captionOf(n, language.value) === caption)
  return found ? pageOfNode(found.id) : undefined
}
const colorName = (color: string) => t(`workshop.map.color.${color}`, color)
const sheetOf = (node: DraftNode) =>
  encounterSheet(
    scenario.value!,
    node,
    pieces.data.value,
    language.value,
    colorName,
    (name, color) => t('workshop.print.tokenLabel', { name, color }),
    (on) => t(`workshop.events.on.${on}`, on),
    stepCaption,
  )

const shown = computed(() => {
  if (!scenario.value) return []
  if (what.value === 'encounter') return scenario.value.nodes.filter((n) => n.id === route.query.node)
  return steps.value
})
/** The diagrams printed: all of them after the booklet's steps, or those of the encounter printed. */
const diagrams = computed(() =>
  (what.value === 'cards' ? [] : bookletDiagrams(what.value === 'encounter' ? shown.value : steps.value)).map(
    ({ node, diagram }) => {
      const board = diagramBoard(diagram)
      return {
        key: `diagram:${node.id}/${diagram.id}`,
        node,
        title: pick(diagram.label, language.value) || diagram.id,
        board,
        under: underOf(node, diagram),
        setup: setupLines(board.map, board.setup, pieces.data.value, language.value, colorName),
        rules: [
          ...(diagram.note ? [{ name: t('play.gmNote'), text: pick(diagram.note, language.value) }] : []),
          ...(diagram.specialRules ?? []).map((r) => ({
            name: pick(r.name, language.value),
            text: pick(r.text, language.value),
          })),
        ],
      }
    },
  ),
)
const sideSteps = computed(() => sideQuestSteps(scenario.value?.nodes ?? []))
const encounters = computed(() => (scenario.value?.nodes ?? []).filter((n) => n.type === 'encounter'))
const options = computed(() => [
  { value: '@booklet', label: t('workshop.print.booklet') },
  ...chapters.value.map((c) => ({
    value: `@chapter:${c.id}`,
    label: t('workshop.print.chapterBooklet', { chapter: chapterCaption(c, language.value) }),
  })),
  { value: '@cards', label: t('workshop.print.cards') },
  ...encounters.value.map((n) => ({
    value: n.id,
    label: `${t('workshop.encounter')} · ${captionOf(n, language.value)}`,
  })),
])
const choice = computed(() =>
  what.value === 'encounter'
    ? String(route.query.node)
    : what.value === 'cards'
      ? '@cards'
      : chapter.value
        ? `@chapter:${chapter.value}`
        : '@booklet',
)
function choose(value: string) {
  const query = { scenario: scenarioId.value, veiled: route.query.veiled, pages: route.query.pages }
  void router.replace({
    query:
      value === '@booklet'
        ? query
        : value.startsWith('@chapter:')
          ? { ...query, chapter: value.slice('@chapter:'.length) }
          : value === '@cards'
            ? { ...query, what: 'cards' }
            : { ...query, node: value },
  })
}

/** What a scene leads to, in words: "The ambush, p. 3". */
const leads = (node: DraftNode) =>
  exitsOf(node)
    // A check's answers are printed in its box
    .filter((exit) => exit.kind !== 'check')
    .map((exit) => ({
    kind: exit.kind,
    name: pick(exit.label, language.value),
    label:
      exit.kind === 'sideQuest' || exit.kind === 'ventureForth'
        ? `${t(`workshop.${exit.kind}`)} : ${pick(exit.label, language.value)}`
        : pick(exit.label, language.value),
    to:
      exit.kind === 'next' && exit.target
        ? goTo(exit.target)
        : exit.target?.startsWith('@')
          ? endingLabel(exit.target)
          : exit.target
            ? stepLabel(exit.target)
            : '—',
  }))
const stepLabel = (id: string) => {
  const caption = stepCaption(scenario.value!.nodes.find((n) => n.id === id)!)
  const page = pageOfNode(id)
  return page ? t('workshop.print.stepAt', { step: caption, number: page }) : caption
}
/** "Continue to The ambush Pg. 3", or an ending. */
const goTo = (id: string) => {
  if (id.startsWith('@')) return endingLabel(id)
  const step = scenario.value!.nodes.find((n) => n.id === id)
  const caption = step ? stepCaption(step) : id
  const page = pageOfNode(id)
  return page ? t('workshop.print.goToAt', { step: caption, number: page }) : t('workshop.print.goTo', { step: caption })
}
/** What the GM reads after the story: notices and checks as the books print them. */
const blocksOf = (node: DraftNode): PrintBlock[] =>
  printBlocks(
    (node.mechanics ?? []).filter((a) => a !== choiceOf(node)),
    language.value,
    (a: DraftAction) => actionLine(a),
    goTo,
  )
/** A Story Round as the books print it (p. 13): three boxes, what to do on the left, the list on the right. */
function roundOf(node: DraftNode) {
  if (node.type !== 'storyRound') return undefined
  const store = storeOf(node)
  const sold = [
    ...store.items.map((line) =>
      t('workshop.print.storeLine', {
        what:
          [
            ...(line.tiers ?? []).map((tier) => t(`workshop.loot.${tier}`)),
            ...(line.types ?? []).map((type) => t(`inventory.types.${type}`)),
          ].join(' · ') || t('storyRound.everything'),
      }),
    ),
    ...(store.upgrades ? [t('storyRound.upgrades')] : []),
    ...(store.unique
      ? [t('workshop.print.storeUnique', { n: store.unique.count, tier: t(`workshop.loot.${store.unique.tier}`) })]
      : []),
  ]
  const all = leads(node)
  const kind = (k: string) => all.filter((l) => l.kind === k).map((l) => `${l.name} → ${l.to}`)
  const bounty = typeof node.bountyDifficulty === 'number' ? [t('workshop.print.bounty', { n: node.bountyDifficulty })] : []
  const none = [t('workshop.print.none')]
  return {
    kicker: t('storyRound.kicker'),
    sections: [
      { title: t('storyRound.phase.shop'), text: [t('workshop.print.shopBox')], items: sold.length ? sold : none },
      { title: t('storyRound.phase.explore'), text: [t('workshop.print.exploreText'), ...bounty], items: kind('sideQuest').length ? kind('sideQuest') : none },
      { title: t('storyRound.phase.ventureForth'), text: [t('workshop.print.ventureText')], items: kind('ventureForth').length ? kind('ventureForth') : none },
    ],
  }
}
const adventurerCards = useAdventurers()
const itemCards = useItems()
const disciplineCards = useDisciplines()
/** The words joined by kind, in the order they come ("Common Items: Scythe (WEAPON), …"). */
function grouped<T>(list: T[], key: (x: T) => string, label: (x: T) => string, line: (key: string, list: string) => string) {
  const groups = new Map<string, string[]>()
  for (const x of list) groups.set(key(x), [...(groups.get(key(x)) ?? []), label(x)])
  return [...groups].map(([k, names]) => line(k, names.join(', ')))
}
/**
 * The scenario's first step as the books print it ("Ready to Adventure", Quick Build Guide): its text with the
 * adventurers it is played with, then the Gear Up list, then each kit as a Quick Build. A standalone's or a
 * bounty's adventurers are shown whatever is unlocked: the adventure names them.
 */
function departureOf(node: DraftNode) {
  const s = scenario.value
  if (!s || node.id !== s.start) return undefined
  const party = partyOf(s)
  const gearUp = ((node.gearUp as LocalizedText[] | undefined) ?? []).map((line) => pick(line, language.value))
  const kits = party.start?.kits ?? []
  const named = [...(party.requiredAdventurers ?? []), ...(party.allowedAdventurers ?? [])]
  if (!gearUp.length && !kits.length && !named.length) return undefined
  const cards = adventurerCards.data.value ?? []
  const cardOf = (who: string) => cards.find((a) => a.id === who || pick(a.name, 'en') === who)
  const names = [...new Set(named.filter((who) => !who.endsWith('/*')).map((who) => {
    const card = cardOf(who)
    return card ? pick(card.fullName ?? card.name, language.value) : who
  }))]
  const items = itemCards.data.value ?? []
  const disciplines = disciplineCards.data.value ?? []
  const quickBuild = kits.map((kit) => {
    const learnt = (kit.disciplines ?? []).map((id) => disciplines.find((d) => d.id === id)).filter((d) => !!d)
    const owned = (kit.items ?? []).map((id) => items.find((i) => i.id === id)).filter((i) => !!i)
    const xp = learnt.reduce((sum, d) => sum + (d.cost ?? 0), 0)
    return {
      title: t('workshop.print.quickBuild', { name: pick(kit.name, language.value) }),
      text: xp ? [t('workshop.print.kitXp', { n: xp })] : [],
      items: [],
      bullets: [
        ...grouped(learnt, (d) => d.tree, (d) => `${pick(d.name, language.value)}${d.level ? ` (LVL ${d.level})` : ''}`,
          (tree, list) => t('workshop.print.kitDisciplines', { tree: t(`storyRound.trees.${tree}`, tree), list })),
        ...grouped(owned, (i) => i.tier ?? 'none', (i) => `${pick(i.name, language.value)} (${t(`inventory.type.${i.type}`, i.type).toUpperCase()})`,
          (tier, list) => t('workshop.print.kitItems', { tier: t(`workshop.loot.${tier}`, tier), list })),
      ],
    }
  })
  return {
    band: 'teal' as const,
    storyFirst: true,
    sections: [
      ...(names.length ? [{ title: t('workshop.print.adventurers'), text: [], items: names }] : []),
      ...(gearUp.length
        ? [{ title: t(s.kind === 'bounty' ? 'workshop.print.quickStart' : 'workshop.print.gearUp'), text: [], items: [], bullets: gearUp }]
        : []),
      ...quickBuild,
    ],
  }
}
/** The systems the adventure brings in, on their own pages before its first step (the books' "New Rules"). */
const newRules = computed(() => {
  const rules = (scenario.value?.newRules as { id: string; name: LocalizedText; text: LocalizedText }[] | undefined) ?? []
  if (what.value !== 'booklet' || chapter.value || !rules.length) return undefined
  return {
    band: 'teal' as const,
    sections: rules.map((rule) => ({
      title: pick(rule.name, language.value),
      text: pick(rule.text, language.value).split('\n').filter((line) => line.trim()),
      items: [],
    })),
  }
})
/** A Story Round's title without its "Story Round:" prefix (the kicker says it). */
const roundTitle = (node: DraftNode) => captionOf(node, language.value).replace(/^[^:]*:\s*/, '')
function actionLine(action: DraftAction): string {
  if (action.do === 'askSkillCheck') {
    // "Zeke : Perception 10" (who makes it, then each skill it may use)
    const who = typeof action.who === 'string' ? undefined : pick(action.who as Record<string, string> | undefined, language.value)
    const skills = ((action.options as { skill: string; difficulty: number }[] | undefined) ?? [])
      .map((o) => `${t(`room.player.skills.${o.skill.toLowerCase()}`, o.skill)} ${o.difficulty}`)
      .join(t('workshop.print.or'))
    return who ? `${who} : ${skills}` : skills
  }
  const amount = typeof action.amount === 'number' ? ` ${action.amount}` : ''
  const label = t(`workshop.events.do.${action.do}`, action.do)
  const text = pick(action.text as Record<string, string> | undefined, language.value)
  return text ? `${label} : ${text}` : `${label}${amount}`
}

/** Every token with a hidden text becomes a card. */
const cards = computed(() =>
  encounters.value.flatMap((node) =>
    sheetOf(node).hidden.flatMap((section) =>
      section.entries
        .filter((e) => e.text.length)
        .map((entry) => ({ key: `${node.id}/${entry.key}`, encounter: captionOf(node, language.value), entry })),
    ),
  ),
)
const cardPages = computed(() => {
  const pages: (typeof cards.value)[] = []
  for (let i = 0; i < cards.value.length; i += 16) pages.push(cards.value.slice(i, i + 16))
  return pages
})

const print = () => window.print()
const pdf = usePrintPdf()
const download = () =>
  pdf.mutate({
    scenario: scenarioId.value,
    node: typeof route.query.node === 'string' ? route.query.node : undefined,
    what: typeof route.query.what === 'string' ? route.query.what : undefined,
    veiled: veiled.value ? undefined : '0',
    pages: inRange.value ? pages.value.trim() : undefined,
    chapter: chapter.value,
  })
const backTo = computed(() =>
  scenarioId.value.startsWith('homebrew:')
    ? { name: 'workshop-editor', params: { name: nameOf(scenarioId.value) } }
    : { name: 'workshop' },
)
</script>

<template>
  <main class="print">
    <div v-if="!embedded" class="toolbar no-print">
      <RouterLink :to="backTo" class="back"
        ><i class="pi pi-arrow-left" aria-hidden="true" /> {{ t('workshop.title') }}</RouterLink
      >
      <Select
        :model-value="choice"
        :options="options"
        option-label="label"
        option-value="value"
        :aria-label="t('workshop.print.what')"
        @update:model-value="choose"
      />
      <InputText
        v-if="what === 'booklet'"
        v-model="pages"
        size="small"
        class="pages"
        :placeholder="t('workshop.print.allPages')"
        :aria-label="t('workshop.print.pages')"
        :title="t('workshop.print.pagesHint')"
        :invalid="!!pages.trim() && !inRange"
      />
      <label class="inline">
        <ToggleSwitch v-model="veiled" input-id="veiled" />
        <span>{{ t('workshop.print.veiled') }}</span>
      </label>
      <span class="spacer" />
      <Button
        :label="pdf.isPending.value ? t('workshop.print.downloading') : t('workshop.print.download')"
        icon="pi pi-download"
        :loading="pdf.isPending.value"
        :disabled="!scenario"
        @click="download"
      />
      <Button :label="t('workshop.print.print')" icon="pi pi-print" severity="secondary" @click="print" />
    </div>
    <p v-if="!embedded" class="hint no-print">{{ t('workshop.print.hint') }}</p>
    <Message v-if="pdf.error.value" severity="error" closable class="no-print" @close="pdf.reset()">
      {{ t('workshop.print.downloadFailed', { message: pdf.error.value.message }) }}
    </Message>

    <div v-if="draft.isPending.value || pieces.isPending.value" class="center no-print">
      <ProgressSpinner :aria-label="t('common.loading')" />
    </div>
    <Message v-else-if="draft.isError.value" severity="error" class="no-print">
      {{ t('common.error', { message: draft.error.value?.message ?? '' }) }}
    </Message>

    <div
      v-else-if="scenario"
      class="sheets"
      :data-paged="paged ? '' : undefined"
      :data-images-ready="pendingImages === 0 ? '' : undefined"
    >
      <!-- Cards of the hidden texts -->
      <template v-if="what === 'cards'">
        <p v-if="!cards.length" class="no-print">{{ t('workshop.print.noCard') }}</p>
        <section v-for="(page, i) in cardPages" :key="i" class="card-page">
          <TokenCard
            v-for="card in page"
            :key="card.key"
            :entry="card.entry"
            :encounter="card.encounter"
            :veiled="veiled"
          />
        </section>
      </template>

      <template v-else>
        <!-- Cover -->
        <section v-if="what === 'booklet'" class="cover" :class="{ outside: outside(1) }">
          <!-- The red band grows with the title: a long one wraps without spilling onto the page -->
          <header class="band">
            <p class="kind">{{ scenario.kind ? t(`workshop.print.kind.${scenario.kind}`, scenario.kind) : '' }}</p>
            <h1>{{ pick(scenario.title, language) }}</h1>
            <h2 v-if="chapter" class="chapter">{{ chapterTitle(chapter) }}</h2>
            <p class="made">{{ scenarioId.startsWith('homebrew:') ? t('workshop.print.made') : 'Taleweaver' }}</p>
          </header>
          <ol class="contents">
            <li v-if="newRules">
              {{ t('workshop.print.newRules') }}
              <span class="dots" />
              <span class="page-number">{{ pageStarts.get('new-rules') }}</span>
            </li>
            <li v-for="node in steps" :key="node.id">
              {{ captionOf(node, language) }}
              <em>{{ node.type === 'encounter' ? t('workshop.encounter') : node.type === 'storyRound' ? t('workshop.storyRound') : t('workshop.scene') }}</em>
              <span class="dots" />
              <span class="page-number">{{ pageStarts.get(node.id) }}</span>
            </li>
            <li v-if="diagrams.length">
              {{ t('workshop.print.diagrams') }}
              <span class="dots" />
              <span class="page-number">{{ pageStarts.get(diagrams[0]!.key) }}</span>
            </li>
          </ol>
        </section>

        <ScenePage
          v-if="newRules"
          id="new-rules"
          :title="t('workshop.print.newRules')"
          narrative=""
          :blocks="[]"
          :leads="[]"
          :round="newRules"
          :first-page="pageOfNode('new-rules')"
          @sheets="onSheets"
        />
        <template v-for="node in shown" :key="node.id">
          <EncounterPage
            v-if="node.type === 'encounter'"
            :sheet="sheetOf(node)"
            :node="node"
            :pieces="pieces.data.value"
            :veiled="veiled"
            :first-page="pageOfNode(node.id)"
            :page-of="pageOfCaption"
            @sheets="onSheets"
          />
          <ScenePage
            v-else
            :id="node.id"
            :title="node.type === 'storyRound' ? roundTitle(node) : captionOf(node, language)"
            :narrative="pick(node.narrative, language)"
            :blocks="blocksOf(node)"
            :question="choiceOf(node) ? pick(choiceOf(node)!.question, language) : undefined"
            :leads="node.type === 'storyRound' ? leads(node).filter((l) => l.kind !== 'sideQuest' && l.kind !== 'ventureForth') : leads(node)"
            :round="roundOf(node) ?? departureOf(node)"
            :first-page="pageOfNode(node.id)"
            :side="sideSteps.has(node.id)"
            @sheets="onSheets"
          />
        </template>
        <DiagramPage
          v-for="d in diagrams"
          :key="d.key"
          :title="d.title"
          :node="d.node"
          :board="d.board"
          :under="d.under"
          :setup="d.setup"
          :rules="d.rules"
          :pieces="pieces.data.value"
          :north-arrow="Number((d.node.map as { northArrow?: number } | undefined)?.northArrow ?? 0)"
          :folio="pageOfNode(d.key)"
        />
      </template>
    </div>
  </main>
</template>

<style scoped>
.print {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 0.75rem;
  padding: 0 1rem 2rem;
}
.toolbar {
  position: sticky;
  top: 0;
  z-index: 2;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.75rem;
  width: min(100%, 8.5in);
  padding: 0.5rem 0;
  background: var(--p-content-background);
}
.back {
  color: var(--p-text-muted-color);
  text-decoration: none;
  font-size: 0.9rem;
}
.pages {
  width: 9rem;
}
.inline {
  display: flex;
  align-items: center;
  gap: 0.4rem;
  font-size: 0.9rem;
}
.spacer {
  flex: 1;
}
.hint {
  margin: 0;
  width: min(100%, 8.5in);
  font-size: 0.85rem;
  color: var(--p-text-muted-color);
}
.center {
  padding: 3rem;
}
.sheets {
  display: flex;
  flex-direction: column;
  gap: 0.4in;
  align-items: center;
}
.sheets > :not(.encounter) {
  box-shadow: 0 2px 12px rgb(0 0 0 / 0.25);
}
.cover {
  box-sizing: border-box;
  width: 8.5in;
  padding: 0.8in 0.9in;
  background: #f3ead8;
  color: #1d1712;
  font-family: 'Optima', 'Candara', 'Segoe UI', sans-serif;
  font-size: 11pt;
  print-color-adjust: exact;
  -webkit-print-color-adjust: exact;
}
.cover {
  min-height: 11in;
  break-after: page;
}
.cover .band {
  margin: -0.8in -0.9in 0.4in;
  padding: 0.8in 0.9in 0.45in;
  min-height: 1.4in;
  background: #6d1a1a;
}
.cover h1 {
  text-wrap: balance;
}
.cover h1 {
  margin: 0;
  color: #f3e9d8;
  font-family: 'Cinzel', 'Trajan Pro', 'Palatino Linotype', 'Book Antiqua', Georgia, serif;
  font-variant: small-caps;
  font-size: 40pt;
  line-height: 1.05;
}
.cover .chapter {
  margin: 0.15in 0 0;
  color: #f3e9d8;
  font-family: 'Cinzel', 'Trajan Pro', 'Palatino Linotype', 'Book Antiqua', Georgia, serif;
  font-variant: small-caps;
  font-size: 22pt;
  font-weight: normal;
}
.cover .kind,
.cover .made {
  margin: 0;
  color: #f3e9d8;
  font-variant: small-caps;
  letter-spacing: 0.12em;
}
.cover .made {
  margin-top: 0.15in;
  font-size: 9pt;
  opacity: 0.8;
}
.contents {
  list-style: none;
  margin: 0.3in 0 0;
  padding: 0;
  display: grid;
  gap: 0.08in;
  font-size: 12pt;
}
.contents li {
  display: flex;
  align-items: baseline;
  gap: 0.1in;
}
.contents em {
  font-size: 9pt;
  color: #6b5b45;
}
.contents .dots {
  flex: 1;
  border-bottom: 1px dotted #6b5b45;
}
.contents .page-number {
  font-weight: 700;
  color: #6d1a1a;
}
.card-page {
  box-sizing: border-box;
  width: 8.5in;
  height: 11in;
  padding: 0.45in 0.4in;
  display: grid;
  grid-template-columns: repeat(4, 1.61in);
  grid-auto-rows: 2.48in;
  gap: 0.1in;
  justify-content: center;
  align-content: start;
  background: #fff;
  break-after: page;
  page: sheet;
}
</style>

<style>
@page {
  size: letter;
  margin: 0.5in 0;
}
@page sheet {
  margin: 0;
}
@media print {
  body {
    background: none !important;
  }
  header.top,
  .no-print {
    display: none !important;
  }
  .print {
    padding: 0 !important;
  }
  .print .sheets {
    gap: 0 !important;
  }
  .print .sheets > * {
    box-shadow: none !important;
  }
  .print .cover {
    page: sheet;
  }
}
</style>

<style>
/* Pages outside the range typed: faded on screen, left out on paper (not scoped: the sheets are in child components) */
.print .sheets .outside {
  opacity: 0.25;
}
@media print {
  .print .sheets .outside {
    display: none !important;
  }
}
</style>
