<script setup lang="ts">
import DiceText from '@/shared/components/DiceText.vue'
import { computed, inject, nextTick, onMounted, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { bandEdges, pageBackground } from '../lib/pageArt'
import type { PrintBlock } from '../lib/printChecks'
import { assetUrl } from '@/shared/api/assets'
import { OUTSIDE_RANGE } from '../lib/pageRange'

/**
 * One scene (a story, an interlude) on US Letter sheets, laid out as the books print their stories
 * (The Cave Sickle Queen, "A Glimpse of Sentience"): teal header (orange for a Side Quest), the text in two justified columns,
 * each paragraph indented, running onto as many sheets as it needs ("Continued ▶", then the title
 * followed by "(continued)"); where it leads closes the last column in a box.
 * As for the encounters, the text is laid out once as columns running to the right; each sheet shows
 * the next two.
 */
const props = defineProps<{
  id: string
  title: string
  narrative: string
  /** What the GM reads after the story (notices, checks with their YES and NO), then the players' question. */
  blocks: PrintBlock[]
  question?: string
  leads: { label?: string; to: string }[]
  /** Page number of its first sheet (booklet): each sheet prints its own, at the outer corner. */
  firstPage?: number
  /** A Side Quest's story: orange header instead of the main quest's teal. */
  side?: boolean
  /** A Story Round: a kicker above the title, then its phases as the books print them (a box each, the list on the right). */
  round?: {
    /** Above the title (a Story Round's "Story Round"): centres the title. */
    kicker?: string
    /** The header's band: purple for a Story Round (default), teal for the pages before the story (Ready to Adventure, New Rules). */
    band?: 'purple' | 'teal'
    /** The narrative is the story told before the boxes (a departure page), not the first box's rules (a Story Round). */
    storyFirst?: boolean
    /** Each box: its text on the left, its list (♦ in small caps) on the right; bullets (◆, plain) under the text, full width without a list. */
    sections: { title: string; text: string[]; items: string[]; bullets?: string[] }[]
  }
}>()

const { t } = useI18n()
const outside = inject(OUTSIDE_RANGE, () => false)
// The book's bands (taken from its pages, title removed): teal for the main quest, orange for a Side Quest
const header = computed(() => ({
  backgroundImage: `url('${assetUrl(`assets/templates/encounter/top/${props.round ? (props.round.band ?? 'purple') : props.side ? 'orange' : 'teal'}-band.jpg`)}')`,
}))
const paragraphs = computed(() => props.narrative.split('\n').filter((p) => p.trim()))

// Two columns of 3.55 in, 0.2 in apart: a sheet shows 7.3 in, and the next one starts 7.5 in further
const PX_PER_IN = 96
const STRIDE = 7.5 * PX_PER_IN
const GAP = 0.2 * PX_PER_IN
const viewport = useTemplateRef<HTMLElement[]>('viewport')
const sheets = ref(1)
async function measure() {
  await nextTick()
  await document.fonts?.ready
  const el = viewport.value?.[0]
  if (!el) return
  sheets.value = Math.max(1, Math.ceil((el.scrollWidth + GAP - 2) / STRIDE))
}
onMounted(measure)
watch(() => [props.narrative, props.blocks, props.question, props.leads], measure, { deep: true })

const emit = defineEmits<{ sheets: [id: string, count: number] }>()
watch(sheets, (count) => emit('sheets', props.id, count), { immediate: true })
const folio = (index: number) => (props.firstPage ? props.firstPage + index : undefined)
</script>

<template>
  <article class="scene-pages" :aria-label="t('workshop.print.pageOf', { name: title })">
    <div
      v-for="k in sheets"
      :key="k"
      class="sheet"
      :class="{ outside: outside(folio(k - 1)) }"
      :style="pageBackground(folio(k - 1))"
    >
      <header class="head" :class="{ centered: round?.kicker }" :style="[header, bandEdges(folio(k - 1))]">
        <h1>
          <span v-if="round?.kicker" class="kicker">{{ round.kicker }}</span>
          {{ title }} <small v-if="k > 1">{{ t('workshop.print.continuedTitle') }}</small>
        </h1>
      </header>
      <div ref="viewport" class="viewport" :aria-hidden="k > 1 ? 'true' : undefined">
        <div class="flow" :class="{ round }" :style="{ transform: `translateX(${-(k - 1) * STRIDE}px)` }">
          <template v-if="round">
            <p v-for="(paragraph, j) in round.storyFirst ? paragraphs : []" :key="`s-${j}`" class="narrative"><DiceText :text="paragraph" /></p>
            <section v-for="(phase, i) in round.sections" :key="`r-${i}`" class="phase">
              <h2>{{ phase.title }}</h2>
              <div class="phase-body" :class="{ single: !phase.items.length }">
                <div>
                  <template v-if="i === 0 && paragraphs.length && !round.storyFirst">
                    <p v-for="(paragraph, j) in paragraphs" :key="j"><DiceText :text="paragraph" /></p>
                  </template>
                  <p v-for="(line, j) in i === 0 && paragraphs.length && !round.storyFirst ? [] : phase.text" :key="`t-${j}`"><DiceText :text="line" /></p>
                  <ul v-if="phase.bullets?.length" class="bullets">
                    <li v-for="(line, j) in phase.bullets" :key="`b-${j}`"><DiceText :text="line" /></li>
                  </ul>
                </div>
                <ul v-if="phase.items.length">
                  <li v-for="(item, j) in phase.items" :key="j">{{ item }}</li>
                </ul>
              </div>
            </section>
          </template>
          <p v-for="(paragraph, i) in round ? [] : paragraphs" :key="i" class="narrative"><DiceText :text="paragraph" /></p>
          <template v-for="(block, i) in blocks" :key="`m-${i}`">
            <div v-if="block.kind === 'cases'" class="check">
              <p class="check-question">
                <strong v-if="block.title" class="flagged">{{ block.title }}</strong>
                <DiceText :text="block.body" />
              </p>
              <div v-for="(item, n) in block.cases" :key="`case-${n}`" class="answer">
                <p class="answer-head">{{ item.label ?? t('workshop.print.otherwise') }} :</p>
                <p v-for="(line, j) in item.outcome.lines" :key="j" class="answer-line"><DiceText :text="line" /></p>
                <p v-if="item.outcome.to" class="answer-line">{{ item.outcome.to }}</p>
                <p v-else-if="item.outcome.below" class="answer-line">{{ t('workshop.print.checkBelow') }}</p>
              </div>
            </div>
            <div v-else-if="block.kind === 'check'" class="check">
              <p class="check-question">
                <strong v-if="block.title" class="flagged">{{ block.title }}</strong>
                <DiceText :text="block.body" />
              </p>
              <div v-for="answer in (['yes', 'no'] as const)" :key="answer" class="answer">
                <p class="answer-head">
                  <span class="box" :class="answer" aria-hidden="true">{{ answer === 'yes' ? '✓' : '✕' }}</span>
                  {{ t(`workshop.print.${block.skill ? (answer === 'yes' ? 'pass' : 'fail') : answer}`) }}
                </p>
                <p v-for="(line, j) in block[answer].lines" :key="j" class="answer-line"><DiceText :text="line" /></p>
                <p v-if="block[answer].to" class="answer-line">{{ block[answer].to }}</p>
                <p v-else-if="block[answer].below" class="answer-line">{{ t('workshop.print.checkBelow') }}</p>
              </div>
            </div>
            <p v-else class="notice">
              <strong v-if="block.title" class="flagged">{{ block.title }}</strong>
              <DiceText :text="block.body" />
            </p>
          </template>
          <p v-if="question" class="question">{{ question }}</p>
          <ul v-if="leads.length" class="leads">
            <li v-for="(lead, i) in leads" :key="i">
              <strong v-if="lead.label">{{ lead.label }} → </strong>{{ lead.to }}
            </li>
          </ul>
        </div>
      </div>
      <footer class="foot">
        <span v-if="k < sheets" class="continued">{{ t('workshop.print.continued') }}</span>
        <span v-if="folio(k - 1)" :class="['folio', { odd: folio(k - 1)! % 2 }]">{{ folio(k - 1) }}</span>
      </footer>
    </div>
  </article>
</template>

<style scoped>
.scene-pages {
  --print-title-font: 'Cinzel', 'Trajan Pro', 'Palatino Linotype', 'Book Antiqua', Georgia, serif;
  --print-body-font: 'Optima', 'Candara', 'Segoe UI', sans-serif;
  --ink: #1d1712;
  --rust: #6d1a1a;
  display: flex;
  flex-direction: column;
  gap: 0.4in;
}
@media print {
  .scene-pages {
    gap: 0;
  }
}
.sheet {
  position: relative;
  box-sizing: border-box;
  width: 8.5in;
  height: 11in;
  overflow: hidden;
  background-color: #d8c6a4;
  background-size: cover;
  color: var(--ink);
  font-family: var(--print-body-font);
  font-size: 9pt;
  line-height: 1.22;
  display: flex;
  flex-direction: column;
  break-after: page;
  page: sheet;
  print-color-adjust: exact;
  -webkit-print-color-adjust: exact;
  box-shadow: 0 2px 12px rgb(0 0 0 / 0.25);
}
@media print {
  .sheet {
    box-shadow: none;
  }
}
.head {
  flex: none;
  height: 1.04in;
  background: #1c7580 center / cover;
  /* Outer edge 70 % transparent (bandEdges): the page's ornaments show through, as in the books */
  mask-image: linear-gradient(to right, rgb(0 0 0 / var(--edge-l, 1)), #000 1.6in, #000 calc(100% - 1.6in), rgb(0 0 0 / var(--edge-r, 1)));
  display: flex;
  align-items: flex-end;
  padding: 0 0.55in 0.2in 0.6in;
}
h1 {
  margin: 0;
  color: #f3e9d8;
  font-family: var(--print-title-font);
  font-variant: small-caps;
  font-weight: 700;
  font-size: 26pt;
  letter-spacing: 0.02em;
  line-height: 1;
}
.head.centered {
  justify-content: center;
  text-align: center;
}
.centered h1 {
  text-shadow: 0 1px 3px rgb(0 0 0 / 0.5);
}
h1 small {
  font-size: 14pt;
}

/* The story: two justified columns, each paragraph indented, as the books print it */
.viewport {
  flex: none;
  width: 7.3in;
  height: 9.25in;
  margin: 0.25in 0.6in 0;
  overflow: hidden;
}
.flow {
  width: 7.3in;
  height: 100%;
  column-width: 3.55in;
  column-gap: 0.2in;
  column-fill: auto;
}
.narrative {
  margin: 0;
  font-family: 'Palatino Linotype', 'Book Antiqua', Georgia, serif;
  font-style: italic;
  font-size: 10pt;
  line-height: 1.3;
  text-align: justify;
  hyphens: auto;
  text-indent: 1.5em;
}
.question {
  margin: 0.08in 0 0;
  font-weight: 700;
}
/* A Story Round: one box per phase, its rules on the left and the list (♦ in small caps) on the right */
.flow.round {
  column-width: auto;
  column-count: 1;
}
.kicker {
  display: block;
  font-size: 13pt;
  letter-spacing: 0.06em;
  margin-bottom: 0.04in;
}
.phase {
  margin: 0 0 0.15in;
  padding: 0.1in 0.18in 0.14in;
  border-radius: 0.1in;
  background: rgb(255 248 232 / 0.55);
  box-shadow: 0 1px 4px rgb(60 40 20 / 0.3);
  break-inside: avoid;
}
.phase h2 {
  margin: 0 0 0.08in;
  padding-bottom: 0.03in;
  border-bottom: 1px solid var(--ink);
  font-family: var(--print-title-font);
  font-variant: small-caps;
  font-size: 14pt;
  letter-spacing: 0.03em;
}
.phase-body {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 0.2in;
}
.phase-body.single {
  grid-template-columns: 1fr;
}
.phase-body p {
  margin: 0 0 0.08in;
}
.phase-body ul {
  margin: 0;
  padding: 0;
  list-style: none;
  font-variant: small-caps;
  font-weight: 700;
}
.phase-body li {
  padding-left: 1em;
  text-indent: -1em;
  margin-bottom: 0.05in;
}
.phase-body li::before {
  content: '♦ ';
}
.phase-body ul.bullets {
  margin: 0 0 0.08in;
  font-variant: normal;
  font-weight: normal;
}
.phase-body ul.bullets li::before {
  content: '◆ ';
}
/* The GM's part, as the books print it: a notice, or a check with its YES and NO bars */
.notice,
.check {
  margin: 0.12in 0 0;
  padding: 0.07in 0.1in;
  border-radius: 0.08in;
  background: rgb(150 115 70 / 0.25);
  break-inside: avoid;
}
.notice strong,
.check-question strong {
  display: block;
}
.check-question {
  margin: 0 0 0.05in;
}
.flagged::before {
  content: '⚑ ';
  color: #c0571b;
}
.answer {
  margin-top: 0.05in;
  background: rgb(255 248 232 / 0.45);
  border-radius: 0.04in;
}
.answer-head {
  margin: 0;
  padding: 0.03in 0.08in;
  background: rgb(150 115 70 / 0.3);
  font-weight: 700;
}
.box {
  display: inline-block;
  width: 1.1em;
  height: 1.1em;
  margin-right: 0.3em;
  border-radius: 0.2em;
  background: var(--ink);
  color: #f3e9d8;
  font-size: 0.8em;
  line-height: 1.1em;
  text-align: center;
}
.answer-line {
  margin: 0;
  padding: 0.03in 0.08in;
  font-style: italic;
}
/* Where it leads: a box closing the text, as "Continue to …, Pg. 10" */
.leads {
  margin: 0.15in 0 0;
  padding: 0.06in 0.1in 0.06in 1.6em;
  border-radius: 0.08in;
  background: rgb(150 115 70 / 0.35);
  font-style: italic;
  break-inside: avoid;
}

.foot {
  position: absolute;
  left: 0.6in;
  right: 0.55in;
  bottom: 0.14in;
  display: flex;
  justify-content: space-between;
  font-family: var(--print-title-font);
  font-size: 9pt;
  font-weight: 700;
}
.folio {
  order: -1;
}
.folio.odd {
  order: 1;
  margin-left: 0.2in;
}
/* Alone on the last sheet (no "Continued"), an odd page number still sits at the right corner */
.folio.odd:only-child {
  margin-left: auto;
}
.continued {
  margin-left: auto;
  font-variant: small-caps;
  letter-spacing: 0.05em;
}
</style>
