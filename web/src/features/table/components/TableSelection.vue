<script setup lang="ts">
import DiceText from '@/shared/components/DiceText.vue'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import Chip from 'primevue/chip'
import InputGroup from 'primevue/inputgroup'
import InputNumber from 'primevue/inputnumber'
import Select, { type SelectChangeEvent } from 'primevue/select'
import Tag from 'primevue/tag'
import { useEffects, type Combatant } from '@/features/catalog'
import {
  actionCosts,
  paidThisTurn,
  healthLeft,
  type AdventurerState,
  type EncounterCommand,
  type EncounterState,
  type LogEntry,
} from '@/features/games'
import { ruleOfToken, useReference } from '@/features/reference'
import type { ScenarioNode } from '@/features/scenarios'
import { figureLabel, tokenLabel } from '@/shared/lib/figureNames'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import type { BoardLayout, Selection } from '../lib/layout'
import CardButton from '@/shared/components/CardButton.vue'
import FigureMarks from './FigureMarks.vue'
import MovePreview from './MovePreview.vue'
import { useMovePreview } from '../lib/movePreview'
import RangePreview from './RangePreview.vue'
import { useRangePreview } from '../lib/rangePreview'

/** What can be done with the selected figure, token or hidden area. */
const props = defineProps<{
  selection: Selection
  layout: BoardLayout
  encounter: EncounterState
  node: ScenarioNode | undefined
  cards: Map<string, Combatant>
  /** Reports are refused right now (a question other than an AI step is pending). */
  locked: boolean
  /** The party: an adventurer's Health and SP. */
  party?: AdventurerState[]
  /** The journal: what the selected figure paid this turn. */
  log?: LogEntry[]
}>()
const emit = defineEmits<{ command: [command: EncounterCommand]; close: []; duel: [figure: string] }>()

const { t, te } = useI18n()
const { language } = storeToRefs(usePreferences())

const adventurer = computed(() =>
  props.selection.kind === 'figure' && props.selection.id.startsWith('adventurer:')
    ? props.selection.id.slice('adventurer:'.length)
    : undefined,
)
const combatant = computed(() =>
  props.selection.kind === 'figure' && !adventurer.value
    ? props.encounter.combatants.find((c) => c.instance === props.selection.id)
    : undefined,
)
const ally = computed(() =>
  props.selection.kind === 'figure'
    ? props.encounter.allies?.find((a) => `ally:${a.id}` === props.selection.id)
    : undefined,
)
/** Who shares this Esper's Damage, and may spend a Summon token on it (rulebook p. 75). */
const summoner = computed(() =>
  ally.value?.esper ? props.party?.find((a) => a.name === ally.value?.owner) : undefined,
)
/** The movement range drawn on the board: its controls live here, with the figure's other details. */
const ranged = useRangePreview({
  layout: computed(() => props.layout),
  encounter: computed(() => props.encounter),
  selected: computed(() => props.selection),
  party: computed(() => props.party),
})
const nameOfFigure = (id: string) => figureLabel(id)
const moves = useMovePreview({
  layout: computed(() => props.layout),
  encounter: computed(() => props.encounter),
  selected: computed(() => props.selection),
  cards: computed(() => props.cards),
  party: computed(() => props.party),
})
const fromOpponent = ref(true)
const useToken = ref(false)
const card = computed(() => {
  const id = combatant.value?.card ?? ally.value?.card
  return id ? props.cards.get(id) : undefined
})
/** The selected adventurer's sheet: Damage, maximum HP, SP. */
const member = computed(() => props.party?.find((a) => a.name === adventurer.value))
const token = computed(() =>
  props.selection.kind === 'token' ? props.encounter.tokens.find((tk) => tk.id === props.selection.id) : undefined,
)
const tokenRule = computed(() => (token.value ? props.node?.tokens[token.value.key] : undefined))
const reference = useReference()
/** The rulebook's line on the selected token (terrain, Plank…). */
const tokenHelp = computed(() =>
  reference.data.value ? ruleOfToken(reference.data.value, token.value?.type) : undefined,
)
const area = computed(() =>
  props.selection.kind === 'area'
    ? props.layout.tiles.find((tile) => tile.hidden?.id === props.selection.id)?.hidden
    : undefined,
)

const title = computed(() => {
  if (adventurer.value) return adventurer.value
  if (ally.value) return pick(ally.value.name, language.value) || ally.value.id
  if (combatant.value) return figureLabel(combatant.value.instance)
  if (token.value) return tokenLabel(token.value.key, t, te)
  if (area.value) return pick(area.value.name, language.value) || area.value.id
  return ''
})

/** Health printed on the card (an adventurer's: with their equipment), and what is left of it. */
const health = computed(() => {
  if (member.value) return member.value.health || undefined
  if (ally.value) return ally.value.health ?? undefined
  const value = combatant.value?.health ?? card.value?.stats?.health
  return typeof value === 'number' ? value : undefined
})
const damageTaken = computed(() => combatant.value?.damage ?? ally.value?.damage ?? member.value?.damage ?? 0)
const left = computed(() => healthLeft(damageTaken.value, health.value))
/** Who takes the Damage: a combatant, or "adventurer:<name>". */
const vitalsTarget = computed(() =>
  combatant.value ? combatant.value.instance : member.value || ally.value ? props.selection.id : undefined,
)
/** Who holds SP: an adventurer, or an ally. */
const spHolder = computed(() => {
  const held = member.value ?? ally.value
  if (!held) return undefined
  return {
    id: member.value ? member.value.name : props.selection.id,
    stamina: held.stamina ?? 0,
    max: held.staminaMax ?? 5,
    defeated: !!held.defeated,
  }
})
const spId = computed(() => (member.value ? `adventurer:${member.value.name}` : props.selection.id))
/** What the selected adventurer or ally paid this turn, by action. */
const paid = computed(() =>
  spHolder.value && props.log ? paidThisTurn(props.log, spId.value) : new Map<string, number>(),
)
// "+2 spaces" paid: the movement range counts them (taken back: no longer)
watch(
  () => paid.value.get('extraMove') ?? 0,
  (now, before) => {
    if (before !== undefined && now !== before) moves.extraSp.value = now
  },
)
const defeated = computed(() => combatant.value?.defeated ?? ally.value?.defeated ?? member.value?.defeated ?? false)

function stamina(by: number) {
  if (!spHolder.value) return
  const value = Math.max(0, Math.min(spHolder.value.max, spHolder.value.stamina + by))
  emit('command', { type: 'stamina', adventurer: spHolder.value.id, value })
}

const amount = ref<number | null>(null)
const effect = ref<string | null>('')
watch(
  () => props.selection,
  () => {
    amount.value = null
    effect.value = ''
    fromOpponent.value = true
    useToken.value = false
  },
)

/** One tap for the usual amounts: no typing. */
const quickAmounts = [1, 2, 3, 4, 5]
function hit(n: number) {
  amount.value = n
  damage(1)
}
function damage(sign: 1 | -1) {
  if (vitalsTarget.value && amount.value) {
    const shared =
      sign === 1 && summoner.value ? { fromOpponent: fromOpponent.value, tokens: useToken.value ? 1 : undefined } : {}
    emit('command', { type: 'damage', instance: vitalsTarget.value, amount: sign * amount.value, ...shared })
    useToken.value = false
  }
  amount.value = null
}

/** Who the Effects go on (a combatant still in play, or an adventurer), and those it has. */
const effectTarget = computed(() =>
  combatant.value && !combatant.value.defeated
    ? combatant.value.instance
    : (adventurer.value && !member.value?.defeated) || (ally.value && !ally.value.defeated)
      ? props.selection.id
      : undefined,
)
const figureEffects = computed(
  () =>
    combatant.value?.effects ??
    ally.value?.effects ??
    props.encounter.adventurers.find((a) => a.name === adventurer.value)?.effects ??
    [],
)

/** The Effects of the rules, for the list; a home-made one can still be typed. */
const effects = useEffects()
const effectById = computed(() => new Map((effects.data.value ?? []).map((e) => [e.id, e])))
const effectOptions = computed(() =>
  (effects.data.value ?? [])
    .filter((e) => !figureEffects.value.includes(e.id))
    .map((e) => ({
      value: e.id,
      label: pick(e.name, language.value),
      text: pick(e.text, language.value),
      polarity: e.polarity,
      status: e.condition === 'status',
    })),
)
/** "Poison", "poison" or a home-made effect, as the engine keeps it (the catalogue id when known). */
function effectId(typed: string): string {
  const value = typed.trim().toLowerCase()
  const known = (effects.data.value ?? []).find(
    (e) => e.id === value || pick(e.name, language.value).toLowerCase() === value,
  )
  return known?.id ?? value
}
const effectLabel = (id: string) => {
  const known = effectById.value.get(id)
  return known ? pick(known.name, language.value) : id
}
const effectTitle = (id: string) => pick(effectById.value.get(id)?.text, language.value)
const effectClass = (id: string) => `effect-${effectById.value.get(id)?.polarity ?? 'other'}`

function addEffect() {
  const value = effectId(effect.value ?? '')
  if (effectTarget.value && value)
    emit('command', { type: 'effect', instance: effectTarget.value, effect: value, active: true })
  effect.value = ''
}

/** Picked in the list: added at once (typing waits for Enter or +). */
function pickEffect(event: SelectChangeEvent) {
  if (event.originalEvent?.type !== 'input' && effectById.value.has(String(event.value))) addEffect()
}
</script>

<template>
  <section class="selection" :aria-label="t('table.selection', { name: title })">
    <header>
      <span v-if="combatant" class="number" aria-hidden="true">{{ combatant.number || '·' }}</span>
      <span v-else-if="adventurer || ally" class="number adventurer" aria-hidden="true"><i class="pi pi-user" /></span>
      <span class="who">
        <strong>{{ title }}</strong>
        <small v-if="ally">
          {{ ally.owner ? t('allies.of', { name: ally.owner }) : t('allies.ofParty') }}
          <template v-if="ally.force"> · {{ t('allies.force', { n: ally.force }) }}</template>
        </small>
        <small v-else-if="card && !combatant">{{ pick(card.name, language) }}</small>
        <CardButton v-if="card && combatant" :image="card.image" :name="pick(card.name, language)" />
        <small v-else-if="adventurer">{{ t('table.adventurer') }}</small>
      </span>
      <Tag v-if="combatant?.aggro" :value="t('play.aggro')" severity="danger" />
      <Tag
        v-if="encounter.paralyzeImmune?.includes(selection.kind === 'figure' ? selection.id : '')"
        :value="t('play.paralyzeImmune')"
        severity="info"
      />
      <Tag v-if="member?.defeated" :value="t('play.adventurerDefeatedTag')" severity="secondary" />
      <Button icon="pi pi-times" text rounded size="small" :aria-label="t('table.close')" @click="emit('close')" />
    </header>

    <p v-if="tokenHelp" class="rule-help">
      <strong>{{ pick(tokenHelp.name, language) }}</strong> : <DiceText :text="pick(tokenHelp.text, language)" />
    </p>
    <template v-if="vitalsTarget">
      <div class="vitals">
        <span class="hp-text">{{ left.text }} {{ t('play.health') }}</span>
        <span class="hp-bar" aria-hidden="true"><span :class="left.tone" :style="{ width: `${left.share}%` }" /></span>
      </div>

      <!-- Damage first: what the GM notes most often -->
      <InputGroup class="damage">
        <InputNumber
          v-model="amount"
          :min="0"
          :max="999"
          size="small"
          :placeholder="t('play.damage')"
          :aria-label="`${t('play.damage')} ${title}`"
          :disabled="locked"
          @keydown.enter="damage(1)"
        />
        <Button
          :label="t('play.addDamage')"
          icon="pi pi-minus-circle"
          size="small"
          severity="warn"
          :disabled="locked || defeated"
          @click="damage(1)"
        />
        <Button
          :label="t('play.heal')"
          icon="pi pi-heart"
          size="small"
          severity="secondary"
          :disabled="locked"
          @click="damage(-1)"
        />
      </InputGroup>
      <div class="quick" role="group" :aria-label="t('play.addDamage')">
        <Button
          v-for="n in quickAmounts"
          :key="n"
          :label="`−${n}`"
          :aria-label="`${t('play.addDamage')} ${n}`"
          size="small"
          outlined
          severity="warn"
          :disabled="locked || defeated"
          @click="hit(n)"
        />
      </div>
      <div v-if="spHolder" class="stamina">
        <span class="sp-text">{{ t('play.stamina', { sp: spHolder.stamina, max: spHolder.max }) }}</span>
        <span class="sp-dots" aria-hidden="true">
          <span v-for="i in spHolder.max" :key="i" :class="{ on: i <= spHolder.stamina }" />
        </span>
        <Button
          icon="pi pi-minus"
          text
          rounded
          size="small"
          :aria-label="t('play.spendStamina')"
          :disabled="locked || spHolder.defeated || !spHolder.stamina"
          @click="stamina(-1)"
        />
        <Button
          icon="pi pi-plus"
          text
          rounded
          size="small"
          :aria-label="t('play.gainStamina')"
          :disabled="locked || spHolder.defeated || spHolder.stamina >= spHolder.max"
          @click="stamina(1)"
        />
      </div>
      <!-- What its actions cost (p. 32): one click spends it -->
      <div v-if="spHolder && !spHolder.defeated" class="costs">
        <span v-for="[action, cost] in actionCosts" :key="action" class="cost" :class="{ paid: paid.get(action) }">
          <Button
            :label="`${t(`turnTools.action.${action}`)} ${cost}`"
            size="small"
            :outlined="!paid.get(action)"
            :badge="(paid.get(action) ?? 0) > 1 ? `×${paid.get(action)}` : undefined"
            :severity="spHolder.stamina < cost ? 'danger' : 'secondary'"
            :title="spHolder.stamina < cost ? t('turnTools.short') : undefined"
            :aria-pressed="!!paid.get(action)"
            :disabled="locked"
            @click="emit('command', { type: 'spend', figure: selection.id, action })"
          />
          <!-- Paid this turn: given back here, without searching the journal -->
          <Button
            v-if="paid.get(action)"
            icon="pi pi-times"
            size="small"
            text
            :aria-label="t('turnTools.refund', { action: t(`turnTools.action.${action}`) })"
            :title="t('turnTools.refund', { action: t(`turnTools.action.${action}`) })"
            :disabled="locked"
            @click="emit('command', { type: 'refund', figure: selection.id, action })"
          />
        </span>
      </div>
      <MovePreview
        v-if="moves.figure.value && !defeated"
        v-model:shown="moves.shown.value"
        v-model:extra-sp="moves.extraSp.value"
        v-model:bonus="moves.bonus.value"
        :flight="moves.flight.value"
        :base="moves.base.value"
        :sp-left="moves.spLeft.value"
        :moved="moves.moved.value"
        :adventurer="!!moves.member.value"
        :total="moves.total.value"
        :with-sp="moves.withSp.value"
        @update:flight="moves.setFlight"
      />
      <RangePreview
        v-if="ranged.weapons.value.length && !defeated"
        v-model:shown="ranged.shown.value"
        :weapons="ranged.weapons.value"
        :targets="ranged.targets.value"
        :name-of="nameOfFigure"
      />

      <div v-if="ally && summoner && !ally.defeated" class="esper">
        <label>
          <Checkbox v-model="fromOpponent" binary />
          {{ t('allies.fromOpponent', { name: figureLabel(summoner.name) }) }}
        </label>
        <label v-if="summoner.summonTokens">
          <Checkbox v-model="useToken" binary />
          {{ t('allies.useToken', { n: summoner.summonTokens }) }}
        </label>
        <Button
          :label="t('allies.dismiss')"
          size="small"
          severity="secondary"
          text
          :disabled="locked"
          @click="emit('command', { type: 'dismissAlly', ally: selection.id })"
        />
        <Button
          :label="t('allies.dismissInstead')"
          size="small"
          severity="secondary"
          text
          :disabled="locked"
          @click="emit('command', { type: 'dismissAlly', ally: selection.id, ignoreDamage: true })"
        />
      </div>
    </template>

    <template v-if="effectTarget">
      <div class="effects">
        <Chip
          v-for="e in figureEffects"
          :key="e"
          :label="effectLabel(e)"
          :title="effectTitle(e)"
          :class="effectClass(e)"
          removable
          :aria-label="t('play.removeEffect', { effect: e })"
          @remove="emit('command', { type: 'effect', instance: effectTarget!, effect: e, active: false })"
        />
        <form @submit.prevent="addEffect">
          <InputGroup>
            <Select
              v-model="effect"
              :options="effectOptions"
              option-label="label"
              option-value="value"
              editable
              size="small"
              :placeholder="t('play.effect')"
              :aria-label="t('play.effect')"
              :disabled="locked"
              @change="pickEffect"
              @keydown.enter.prevent="addEffect"
            >
              <template #option="{ option }">
                <span class="effect-option">
                  <span>
                    <strong>{{ option.label }}</strong>
                    <Tag
                      :value="t(option.polarity === 'positive' ? 'play.positive' : 'play.negative')"
                      :severity="option.polarity === 'positive' ? 'success' : 'danger'"
                    />
                    <Tag v-if="option.status" :value="t('play.statusEffect')" severity="secondary" />
                  </span>
                  <small>{{ option.text }}</small>
                </span>
              </template>
            </Select>
            <Button
              type="submit"
              icon="pi pi-plus"
              size="small"
              severity="secondary"
              :aria-label="t('play.addEffect')"
              :disabled="locked || !effect?.trim()"
            />
          </InputGroup>
        </form>
      </div>
    </template>

    <template v-if="selection.kind === 'figure'">
      <div class="footer">
        <Button
          v-if="adventurer || (ally && !ally.defeated) || (combatant && !combatant.defeated)"
          :label="t('duel.open')"
          icon="pi pi-bolt"
          size="small"
          severity="contrast"
          @click="emit('duel', selection.id)"
        />
        <Button
          v-if="combatant && !combatant.defeated"
          :label="t('play.targeted')"
          :title="t('play.targetedHint')"
          icon="pi pi-bullseye"
          size="small"
          severity="secondary"
          outlined
          :disabled="locked || combatant.attacked"
          @click="emit('command', { type: 'target', instance: combatant.instance })"
        />
        <Button
          v-if="vitalsTarget && !defeated"
          :label="t('play.defeat')"
          icon="pi pi-times-circle"
          size="small"
          severity="danger"
          outlined
          :disabled="locked"
          @click="emit('command', { type: 'defeat', instance: vitalsTarget! })"
        />
      </div>
      <p class="hint"><i class="pi pi-arrows-alt" aria-hidden="true" /> {{ t('table.moveHint') }}</p>
    </template>

    <FigureMarks
      v-if="effectTarget"
      :id="effectTarget"
      :encounter="encounter"
      :party="party"
      :cards="cards"
      :locked="locked"
      @command="emit('command', $event)"
    />
    <template v-if="token">
      <template v-if="token.type?.endsWith('/bulb')">
        <Button
          :label="token.flipped ? t('table.bulbFlipped') : t('table.flipBulb')"
          icon="pi pi-refresh"
          size="small"
          severity="secondary"
          :disabled="locked"
          @click="emit('command', { type: 'flipToken', token: token.id })"
        />
      </template>
      <template v-if="token.type?.endsWith('/poppet')">
        <Button
          v-for="figure in encounter.adventurers.filter((a) => !a.defeated)"
          :key="figure.name"
          :label="t('table.poppetBreak', { name: figure.name })"
          size="small"
          severity="secondary"
          :disabled="locked"
          @click="
            emit('command', { type: 'react', figure: token.id, kind: 'poppet', against: `adventurer:${figure.name}` })
          "
        />
      </template>
      <p v-if="tokenRule?.activation">{{ pick(tokenRule.activation, language) }}</p>
      <Button
        v-if="tokenRule"
        class="start"
        :label="t('table.activate')"
        size="small"
        :disabled="locked"
        @click="emit('command', { type: 'activateToken', token: token.key })"
      />
      <p v-else class="hint">{{ t('table.notActivatable') }}</p>
      <p v-if="token.area" class="hint">
        <i class="pi pi-arrows-alt" aria-hidden="true" /> {{ t('table.moveTokenHint') }}
      </p>
      <Button
        class="start"
        :label="t('table.removeToken')"
        :title="t('table.removeTokenHint')"
        icon="pi pi-trash"
        size="small"
        severity="secondary"
        outlined
        :disabled="locked"
        @click="emit('command', { type: 'correct', field: 'token', item: token.id, active: false })"
      />
    </template>

    <template v-if="area">
      <p class="hint">{{ t('table.revealHint') }}</p>
      <Button
        class="start"
        :label="t('table.reveal')"
        icon="pi pi-eye"
        size="small"
        :disabled="locked"
        @click="emit('command', { type: 'revealArea', area: area.id })"
      />
    </template>
  </section>
</template>

<style scoped>
.esper {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.35rem;
  font-size: 0.85rem;
}
.esper label {
  display: flex;
  align-items: center;
  gap: 0.35rem;
  width: 100%;
}
.rule-help {
  margin: 0.4rem 0;
  font-size: 0.9rem;
}
.selection {
  display: flex;
  flex-direction: column;
  gap: 0.6rem;
  padding: 0.75rem;
  border: 1px solid var(--p-content-border-color);
  border-left: 3px solid var(--p-yellow-400);
  border-radius: var(--p-content-border-radius);
  background: var(--p-content-background);
}
header {
  display: flex;
  align-items: center;
  gap: 0.5rem;
}
.number {
  display: grid;
  place-items: center;
  flex: none;
  width: 1.8rem;
  height: 1.8rem;
  border-radius: 50%;
  background: var(--p-red-600);
  color: #fff;
  font-weight: 700;
  font-size: 0.9rem;
}
.number.adventurer {
  background: var(--p-sky-600);
}
.who {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-width: 0;
  line-height: 1.2;
}
.who small {
  color: var(--p-text-muted-color);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.vitals {
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
}
.hp-text {
  font-variant-numeric: tabular-nums;
  font-weight: 600;
}
.hp-bar {
  height: 0.45rem;
  border-radius: 1rem;
  background: var(--p-content-border-color);
  overflow: hidden;
}
.stamina {
  display: flex;
  align-items: center;
  gap: 0.4rem;
}
.quick {
  display: flex;
  gap: 0.25rem;
}
.quick :deep(.p-button-sm) {
  flex: 1;
  padding: 0.1rem 0.3rem;
}
.costs {
  display: flex;
  flex-wrap: wrap;
  gap: 0.25rem;
}
.cost {
  display: inline-flex;
  align-items: center;
}
.cost.paid :deep(.p-button-text) {
  padding: 0.1rem 0.2rem;
}
.costs :deep(.p-button-sm) {
  padding: 0.1rem 0.35rem;
  font-size: 0.8rem;
}
.sp-text {
  font-variant-numeric: tabular-nums;
  font-weight: 600;
}
.sp-dots {
  display: inline-flex;
  gap: 0.2rem;
  margin-inline-end: auto;
}
.sp-dots span {
  width: 0.7rem;
  height: 0.7rem;
  border-radius: 50%;
  background: var(--p-content-border-color);
}
.sp-dots span.on {
  background: var(--p-red-500);
}
.hp-bar span {
  display: block;
  height: 100%;
  background: var(--p-green-600);
  transition: width 0.2s;
}
.hp-bar span.low {
  background: var(--p-orange-500);
}
.hp-bar span.critical {
  background: var(--p-red-600);
}
.damage :deep(.p-inputnumber input) {
  width: 4.5rem;
}
.effects {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.35rem;
}
.effect-option {
  display: flex;
  flex-direction: column;
  gap: 0.15rem;
  max-width: 22rem;
  white-space: normal;
}
.effect-option > span {
  display: flex;
  gap: 0.35rem;
  align-items: center;
}
.effect-option small {
  color: var(--p-text-muted-color);
}
.effect-positive {
  background: var(--p-green-100);
  color: var(--p-green-800);
}
.effect-negative {
  background: var(--p-red-100);
  color: var(--p-red-800);
}
.effects form {
  flex: 1 1 10rem;
}
.footer {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}
.start {
  align-self: flex-start;
}
p {
  margin: 0;
}
.hint {
  font-size: 0.8rem;
  color: var(--p-text-muted-color);
}
.who :deep(.card-button) {
  align-self: flex-start;
}
.who :deep(.card-button .p-button) {
  padding: 0.1rem 0.3rem;
  margin-left: -0.3rem;
}
</style>
