<script setup lang="ts">
import DiceText from '@/shared/components/DiceText.vue'
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import {
  AdviceList,
  settled as isSettled,
  type Skipped,
  strikesOfTurn,
  type Advice,
  type Strike,
  type Suggestion,
} from '@/features/ai'
import type { Combatant } from '@/features/catalog'
import { figureLabel, namedIn as named, tokenLabel } from '@/shared/lib/figureNames'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import type { Answer, Cell, EncounterState, LogEntry, Prompt } from '../../api/types'
import { currentTurn } from '../../lib/currentTurn'
import { formatLog } from '../../lib/formatLog'
import { shortId } from '../../lib/ids'
import { figureName } from '../../lib/play'
import PromptPanel from '../PromptPanel.vue'
import CardButton from '@/shared/components/CardButton.vue'

/**
 * The turn being played, always in view: whose turn it is, what the AI said so far (kept until the
 * next turn, to play it out on the table), and the question waiting for the GM.
 */
const props = defineProps<{
  encounter: EncounterState
  log: LogEntry[]
  prompt: Prompt | undefined
  cards: Map<string, Combatant>
  pending: boolean
  /** Yes and no are in the thumb bar. */
  answeredBelow?: boolean
  /** The board's answer to the pending AI condition. */
  suggestion?: Suggestion
  /** What the board suggests for each AI instruction (targets, moves). */
  advice?: Map<LogEntry, Advice[]>
  /** The steps the auto mode answered "no" this turn. */
  skipped?: Skipped[]
  /** The last of them can still be taken back. */
  correctable?: boolean
  /** Figures of the group that still have an action to play: the next one's question waits for them. */
  waiting?: string[]
}>()
const emit = defineEmits<{
  answer: [answer: Answer]
  duel: [figure: string, target?: string, spell?: boolean, strike?: string]
  move: [figure: string, to: Cell]
  correct: []
  finish: [figure: string]
}>()

const { t, te } = useI18n()
const { language, autoAi } = storeToRefs(usePreferences())
/** An AI turn: the auto mode's switch shows. */
const aiTurn = computed(
  () => turn.value.kind === 'combatants' || turn.value.kind === 'idle' || props.prompt?.kind === 'aiCondition',
)
/** Why the board answers so, its figures and its token by their names. */
function reasonOf({ key, args }: Suggestion['reason']) {
  const token = typeof args.token === 'string' ? { token: tokenLabel(args.token, t, te) } : {}
  return named(t(`ai.reason.${key}`, { ...args, ...token }))
}
const skippedLines = computed(() =>
  (props.skipped ?? []).map((s) => ({
    key: s.key,
    question: pick(s.question, language.value),
    reason: reasonOf(s.suggestion.reason),
  })),
)

const turn = computed(() => currentTurn(props.encounter, props.log))
const actingCombatant = computed(() => {
  const instance = turn.value.acting ?? props.prompt?.instance
  const figure = props.encounter.combatants.find((c) => c.instance === instance)
  return figure ? props.cards.get(figure.card) : undefined
})
const actingCard = computed(() => (actingCombatant.value ? pick(actingCombatant.value.name, language.value) : ''))
const heading = computed(() => {
  const value = turn.value
  switch (value.kind) {
    case 'before':
      return t('play.turnBefore')
    case 'between':
      return t('play.turnBetween')
    case 'adventurer':
      return t('play.turnAdventurer', { name: value.who ?? '' })
    case 'ally': {
      const by = value.playedBy ? ` · ${t('log.playedBy', { name: value.playedBy })}` : ''
      return t('play.turnAlly', { name: value.who ?? '' }) + by
    }
    case 'combatants':
      return t('play.turnCombatants', { name: figureLabel(value.acting ?? '') })
    case 'idle':
      return t('play.turnIdle', { card: figureLabel(shortId(value.who ?? '')) })
  }
  return ''
})
const strikes = computed(() => strikesOfTurn(props.log))
/** The acting combatant was told to attack or cast and did not yet: the duel helper is one click away. */
const toResolve = computed(() => strikes.value.find((s) => s.figure === turn.value.acting && !settled(s)))
/** Done: as often as asked, or against every target the board still offers when it is one against each. */
const settled = (strike: Strike) => isSettled(strike, props.advice)
const strikesOf = (entry: LogEntry) => strikes.value.filter((s) => s.entry === entry)
/** Without the board's advice (figure off the table, wording not read), the instruction keeps its own button. */
function unadvised(entry: LogEntry) {
  return props.advice?.get(entry)?.some((a) => a.kind === 'attack') ? [] : strikesOf(entry)
}
/** Whom the board suggests for it ("the same target": the one just attacked). */
function suggestedTarget(strike: Strike) {
  const part = strikesOf(strike.entry).findIndex((s) => s.id === strike.id)
  return props.advice?.get(strike.entry)?.filter((a) => a.kind === 'attack')[part]?.target?.id
}
const promptSuggestion = computed(() => {
  const s = props.suggestion
  return s ? { option: s.answer ? 'yes' : 'no', reason: reasonOf(s.reason) } : undefined
})
const hasAdvice = computed(
  () => !!promptSuggestion.value || turn.value.entries.some((e) => props.advice?.get(e)?.length),
)
function positionOf(instance: string | undefined) {
  return props.encounter.combatants.find((c) => c.instance === instance)?.position
}

/** The question comes last, under what was said so far: the card scrolls down to it (and only the card). */
const root = ref<HTMLElement | null>(null)
function toQuestion() {
  if (root.value) root.value.scrollTop = root.value.scrollHeight
}
watch(
  () => props.log.length,
  () => void nextTick(toQuestion),
)
onMounted(toQuestion)

/** The figure whose actions are to play: the first one left behind, else the one acting, else the last one. */
const focus = computed(
  () =>
    props.waiting?.[0] ??
    turn.value.acting ??
    // Its turn over (the next card's question waits): the last figure given instructions
    [...turn.value.entries].reverse().find((e) => e.code === 'aiInstruction')?.args?.instance,
)
/**
 * In auto mode the card keeps what is left to do: the lines of the figure in focus and those about
 * no figure; the other figures' lines, turn markers and duel results go to the detail.
 */
const detailed = ref(false)
watch(focus, () => (detailed.value = false))
const short = computed(() => autoAi.value && aiTurn.value && !detailed.value)
function kept(entry: LogEntry): boolean {
  if (!short.value) return true
  if (entry.code === 'figureTurn' || entry.code.startsWith('attack')) return false
  // A line about another figure (its instructions, its end-of-turn reminder) belongs to its own turn
  return !entry.args?.instance || entry.args.instance === focus.value
}
const hidden = computed(() => turn.value.entries.filter((e) => !kept(e)).length + (props.skipped?.length ?? 0))

const lines = computed(() =>
  turn.value.entries.map((entry) =>
    formatLog(
      entry,
      language.value,
      (key, args) => t(key, args),
      (key) => te(key),
    ),
  ),
)
</script>

<template>
  <section ref="root" class="turn" :aria-label="t('play.turnCard')">
    <p class="heading" :class="turn.kind">
      {{ heading }}
      <i
        v-if="hasAdvice"
        class="pi pi-info-circle caveat"
        role="img"
        :aria-label="t('ai.caveat')"
        :title="t('ai.caveat')"
      />
      <CardButton v-if="actingCombatant && aiTurn" :image="actingCombatant.image" :name="actingCard" />
      <label v-if="aiTurn" class="auto" :title="t('ai.autoHint')">
        <input v-model="autoAi" type="checkbox" />
        {{ t('ai.auto') }}
      </label>
    </p>
    <ol v-if="skippedLines.length && !short" class="skipped" :aria-label="t('ai.skippedLabel')">
      <li v-for="(line, index) in skippedLines" :key="line.key">
        <span><i class="pi pi-forward" /> <DiceText :text="line.question" /></span>
        <small>{{ t('ai.skipped', { reason: line.reason }) }}</small>
        <Button
          v-if="correctable && index === skippedLines.length - 1"
          :label="t('ai.correct')"
          icon="pi pi-undo"
          size="small"
          text
          @click="emit('correct')"
        />
      </li>
    </ol>
    <ol v-if="lines.length" class="lines">
      <template v-for="(line, index) in lines" :key="index">
        <li v-if="kept(turn.entries[index]!)" :class="line.tone">
          <strong v-if="line.title">{{ line.title }}</strong>
          <span v-if="line.text"><DiceText :text="line.text" /></span>
          <AdviceList
            v-if="advice?.get(turn.entries[index]!)?.length"
            :advice="advice.get(turn.entries[index]!)!"
            :name="turn.entries[index]!.args?.instance ?? ''"
            :position="positionOf(turn.entries[index]!.args?.instance)"
            :strikes="strikesOf(turn.entries[index]!)"
            @duel="
              (target, spell, strike) => emit('duel', turn.entries[index]!.args?.instance ?? '', target, spell, strike)
            "
            @move="(to, figure) => emit('move', figure ?? turn.entries[index]!.args?.instance ?? '', to)"
          />
          <template v-for="strike in unadvised(turn.entries[index]!)" :key="strike.id">
            <span v-if="strike.done.length" class="resolved">
              <i class="pi pi-check" /> {{ t('ai.resolved', { names: strike.done.map(figureName).join(', ') }) }}
            </span>
            <Button
              v-if="!settled(strike) && strike.figure !== turn.acting"
              class="duel"
              :label="t('duel.openTurn', { name: figureName(strike.figure) })"
              size="small"
              text
              @click="emit('duel', strike.figure, undefined, strike.spell, strike.id)"
            />
          </template>
        </li>
      </template>
    </ol>
    <Button
      v-if="autoAi && aiTurn && (detailed || hidden)"
      class="detail"
      :label="detailed ? t('ai.lessDetail') : t('ai.moreDetail', { n: hidden })"
      :icon="detailed ? 'pi pi-angle-up' : 'pi pi-angle-down'"
      size="small"
      text
      @click="detailed = !detailed"
    />
    <Button
      v-if="toResolve && turn.acting"
      class="duel"
      :label="t('duel.openTurn', { name: figureName(turn.acting) })"
      icon="pi pi-bolt"
      size="small"
      severity="contrast"
      outlined
      @click="emit('duel', turn.acting, suggestedTarget(toResolve), toResolve.spell, toResolve.id)"
    />
    <div v-if="prompt && waiting?.length" class="waiting">
      <p>{{ t('ai.waiting', { name: figureName(waiting[0]) }) }}</p>
      <Button
        :label="t('ai.finishFigure', { name: figureName(waiting[0]) })"
        icon="pi pi-step-forward"
        size="small"
        severity="secondary"
        @click="emit('finish', waiting[0]!)"
      />
    </div>
    <div v-else-if="prompt">
      <PromptPanel
        :key="log.length"
        :prompt="prompt"
        :pending="pending"
        :suggestion="promptSuggestion"
        :answered-below="answeredBelow"
        @answer="emit('answer', $event)"
      />
    </div>
  </section>
</template>

<style scoped>
.turn {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  min-height: 0;
  overflow-y: auto;
}
/* Who acts, the card and the auto mode stay in view while the card scrolls down to the question */
.heading {
  position: sticky;
  top: -0.75rem;
  z-index: 1;
  padding: 0.75rem 0 0.3rem;
  margin: -0.75rem 0 0;
  /* Opaque: the lines scroll under it */
  background: var(--p-overlay-popover-background);
  font-weight: 700;
  font-size: 1.05rem;
}
.heading.ally,
.heading.adventurer {
  color: var(--p-blue-500);
}
.heading.combatants {
  color: var(--p-orange-600);
}
.duel {
  align-self: flex-start;
}
.lines {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
}
.lines li {
  display: flex;
  flex-direction: column;
  padding: 0.3rem 0.6rem;
  border-left: 3px solid var(--p-content-border-color);
  font-size: 0.92rem;
}
.lines li.ai {
  border-color: var(--p-orange-400);
}
.lines li.alert {
  border-color: var(--p-red-500);
}
.lines li.narrative {
  border-color: var(--p-primary-color);
}
.lines li.reward {
  border-color: var(--p-green-500);
}
.resolved {
  color: var(--p-green-700);
  font-size: 0.85rem;
}
.auto {
  float: right;
  display: inline-flex;
  align-items: center;
  gap: 0.3rem;
  font-size: 0.8rem;
  font-weight: 400;
  color: var(--p-text-muted-color);
  cursor: pointer;
}
.skipped {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.2rem;
  font-size: 0.85rem;
  color: var(--p-text-muted-color);
}
.skipped li {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  padding: 0.2rem 0.6rem;
  border-left: 3px dashed var(--p-content-border-color);
}
.detail {
  align-self: flex-start;
  font-size: 0.8rem;
}
.waiting {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.4rem;
  padding: 0.5rem 0.6rem;
  border-left: 3px solid var(--p-orange-400);
}
.waiting p {
  margin: 0;
  font-size: 0.9rem;
}
.caveat {
  margin-left: 0.3rem;
  font-size: 0.85rem;
  font-weight: 400;
  color: var(--p-text-muted-color);
  cursor: help;
}
.lines li > span {
  white-space: pre-line;
}
.heading :deep(.card-button .p-button) {
  padding: 0 0.3rem;
  font-weight: 400;
  vertical-align: baseline;
}
</style>
