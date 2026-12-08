<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import InputNumber from 'primevue/inputnumber'
import InputText from 'primevue/inputtext'
import MultiSelect from 'primevue/multiselect'
import Select from 'primevue/select'
import { useItemUpgrades } from '@/features/catalog'
import type { Scenario, ScenarioVariable } from '@/features/scenarios'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import type { MidwaySheet, PreparationCommand } from '../../api/preparation'
import type { CampaignState } from '../../api/types'
import { cardsBefore, hiddenCardsByChapter, itemIds } from '../../lib/midway'
import ItemIdsEditor from './ItemIdsEditor.vue'

/** The Adventure Sheet, laid out as the paper one to copy it line by line (midway-start-spec §3.2). */
const props = defineProps<{ scenario: Scenario; campaign: CampaignState; entryNode?: string | null; busy?: boolean }>()
const emit = defineEmits<{ command: [command: PreparationCommand] }>()

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const send = (sheet: MidwaySheet) => emit('command', { type: 'sheet', sheet })
const values = computed(() => props.campaign.variables ?? {})
const nameOf = (v: ScenarioVariable) => pick(v.name, language.value) || v.id

const campaignVariables = computed(() =>
  (props.scenario.variables ?? []).filter((v) => (v.scope ?? 'campaign') === 'campaign'),
)
const storyFlags = computed(() => campaignVariables.value.filter((v) => v.storyFlag))
/** The scenario's own values, with no line on the paper sheet: folded under "Advanced". */
const others = computed(() =>
  campaignVariables.value
    .filter((v) => !v.storyFlag)
    .sort((a, b) => Number(!!b.name) - Number(!!a.name) || nameOf(a).localeCompare(nameOf(b))),
)
const advancedOpen = ref(false)

/** A number typed: sent once the field is left, so that each keystroke is not a command. */
const parsed = (text: string) => (text.trim() === '' ? null : Number(text.replace(/\s/g, '')))
function setGold(text: string) {
  const gold = parsed(text) ?? 0
  if (gold !== props.campaign.gold) send({ gold })
}
function setFlag(id: string, marked: boolean) {
  send({ variables: { [id]: marked ? true : null } })
}
function setNumber(v: ScenarioVariable, value: number | null) {
  const now = values.value[v.id] ?? v.default ?? 0
  if (value === now || (value == null && now === (v.default ?? 0))) return
  send({ variables: { [v.id]: value == null || value === v.default ? null : value } })
}

/** The encounters' Achievements: ticked as on the paper sheet; who completed one is kept when known. */
const achievements = computed(() => {
  const seen = new Map<string, { id: string; name: string }>()
  for (const node of props.scenario.nodes) {
    for (const a of node.achievements ?? []) {
      if (!seen.has(a.id)) seen.set(a.id, { id: a.id, name: pick(a.name, language.value) || a.id })
    }
  }
  return [...seen.values()]
})
const done = computed(() => props.campaign.achievements ?? [])
function setAchievement(id: string, ticked: boolean) {
  const kept = done.value.filter((a) => a.id !== id).map((a) => ({ id: a.id, adventurer: a.adventurer || undefined }))
  send({ achievements: ticked ? [...kept, { id }] : kept })
}

const upgradeCatalog = useItemUpgrades()
const upgrades = computed(() =>
  (upgradeCatalog.data.value ?? [])
    .map((u) => ({ value: u.id, label: pick(u.name, language.value) || u.id }))
    .sort((a, b) => a.label.localeCompare(b.label)),
)

const sizes = ['small', 'medium', 'large', 'xlarge'] as const
const cardSize = ref<(typeof sizes)[number]>('small')
const cardCode = ref('')
const revealed = computed(() => props.campaign.revealedHiddenCards ?? [])
/** The cards the scenario reveals, by chapter, to tick; others are typed below. */
const cardChapters = computed(() => hiddenCardsByChapter(props.scenario))
const known = computed(() => new Set(cardChapters.value.flatMap((g) => g.cards)))
const otherCards = computed(() => revealed.value.filter((c) => !known.value.has(c)))
const entryChapter = computed(() => props.scenario.nodes.find((n) => n.id === props.entryNode)?.chapter)
const suggested = computed(() => cardsBefore(cardChapters.value, entryChapter.value))
function setCard(card: string, ticked: boolean) {
  send({ revealedHiddenCards: ticked ? [...revealed.value, card] : revealed.value.filter((c) => c !== card) })
}
function tickSuggested() {
  send({ revealedHiddenCards: [...new Set([...revealed.value, ...suggested.value])] })
}
function addCard() {
  const code = cardCode.value.trim()
  if (!code) return
  send({ revealedHiddenCards: [...revealed.value, `${cardSize.value}:${code}`] })
  cardCode.value = ''
}
function cardLabel(card: string) {
  const [size, code] = card.split(':')
  return t('sheet.card', { size: t(`sheet.size.${size}`, size ?? ''), code: code ?? card })
}
</script>

<template>
  <div class="sheet">
    <section class="gold">
      <label for="midway-gold">{{ t('midway.gold') }}</label>
      <InputNumber
        input-id="midway-gold"
        :model-value="campaign.gold"
        :min="0"
        :use-grouping="false"
        :disabled="busy"
        @blur="(e: { value: string }) => setGold(e.value)"
      />
    </section>

    <section>
      <h3>{{ t('sheet.storyFlags') }}</h3>
      <p v-if="!storyFlags.length" class="muted">{{ t('sheet.noStoryFlag') }}</p>
      <ul v-else class="flags">
        <li v-for="flag in storyFlags" :key="flag.id">
          <label>
            <Checkbox
              binary
              :model-value="values[flag.id] === true"
              :aria-label="nameOf(flag)"
              :disabled="busy"
              @update:model-value="(marked: boolean) => setFlag(flag.id, marked)"
            />
            <span>{{ nameOf(flag) }}</span>
          </label>
        </li>
      </ul>
    </section>

    <section v-if="achievements.length">
      <h3>{{ t('midway.achievements') }}</h3>
      <ul class="flags">
        <li v-for="a in achievements" :key="a.id">
          <label>
            <Checkbox
              binary
              :model-value="done.some((d) => d.id === a.id)"
              :aria-label="a.name"
              :disabled="busy"
              @update:model-value="(ticked: boolean) => setAchievement(a.id, ticked)"
            />
            <span>{{ a.name }}</span>
          </label>
        </li>
      </ul>
    </section>

    <section>
      <h3>{{ t('sheet.upgrades') }}</h3>
      <MultiSelect
        :model-value="campaign.unlockedUpgrades ?? []"
        :options="upgrades"
        option-label="label"
        option-value="value"
        filter
        display="chip"
        :placeholder="t('sheet.noUpgrade')"
        :aria-label="t('sheet.upgrades')"
        :disabled="busy"
        class="wide"
        @update:model-value="(ids: string[]) => send({ unlockedUpgrades: ids })"
      />
    </section>

    <section>
      <h3>{{ t('sheet.hiddenCards') }}</h3>
      <div v-if="suggested.length" class="suggest">
        <Button
          icon="pi pi-check-square"
          :label="t('midway.tickBefore', { n: suggested.length })"
          severity="secondary"
          size="small"
          :disabled="busy || suggested.every((c) => revealed.includes(c))"
          @click="tickSuggested"
        />
        <small>{{ t('midway.tickBeforeHint') }}</small>
      </div>
      <template v-for="group in cardChapters" :key="group.chapter">
        <details v-if="group.cards.length" :open="group.cards.some((c) => revealed.includes(c))">
          <summary>
            {{ pick(group.title, language) || group.chapter || t('midway.otherSteps') }}
            ({{ group.cards.filter((c) => revealed.includes(c)).length }}/{{ group.cards.length }})
          </summary>
          <ul class="cards">
            <li v-for="card in group.cards" :key="card">
              <label>
                <Checkbox
                  binary
                  :model-value="revealed.includes(card)"
                  :aria-label="cardLabel(card)"
                  :disabled="busy"
                  @update:model-value="(ticked: boolean) => setCard(card, ticked)"
                />
                <span>{{ cardLabel(card) }}</span>
              </label>
            </li>
          </ul>
        </details>
      </template>
      <ul v-if="otherCards.length" class="rows">
        <li v-for="card in otherCards" :key="card">
          <span>{{ cardLabel(card) }}</span>
          <Button
            icon="pi pi-times"
            text
            rounded
            size="small"
            severity="secondary"
            :aria-label="t('midway.removeCard', { card: cardLabel(card) })"
            :disabled="busy"
            @click="setCard(card, false)"
          />
        </li>
      </ul>
      <small class="other">{{ t('midway.otherCard') }}</small>
      <form class="card" @submit.prevent="addCard">
        <Select
          v-model="cardSize"
          :options="sizes.map((s) => ({ value: s, label: t(`sheet.size.${s}`) }))"
          option-label="label"
          option-value="value"
          :aria-label="t('midway.cardSize')"
          size="small"
        />
        <InputText
          v-model="cardCode"
          :placeholder="t('midway.cardCode')"
          :aria-label="t('midway.cardCode')"
          size="small"
        />
        <Button
          type="submit"
          icon="pi pi-plus"
          :label="t('midway.addCard')"
          severity="secondary"
          size="small"
          :disabled="busy || !cardCode.trim()"
        />
      </form>
    </section>

    <section>
      <ItemIdsEditor
        :ids="itemIds(campaign.stash)"
        :label="t('midway.stash')"
        :busy="busy"
        @change="(ids) => send({ stash: ids })"
      />
    </section>

    <section v-if="others.length">
      <Button
        :icon="advancedOpen ? 'pi pi-minus' : 'pi pi-plus'"
        :label="t('midway.advanced', { n: others.length })"
        severity="secondary"
        text
        :aria-expanded="advancedOpen"
        @click="advancedOpen = !advancedOpen"
      />
      <small>{{ t('midway.advancedHint') }}</small>
      <ul v-if="advancedOpen" class="rows">
        <li v-for="v in others" :key="v.id">
          <label v-if="v.type === 'flag'">
            <Checkbox
              binary
              :model-value="values[v.id] === true"
              :aria-label="nameOf(v)"
              :disabled="busy"
              @update:model-value="(marked: boolean) => setFlag(v.id, marked)"
            />
            <span>{{ nameOf(v) }}</span>
          </label>
          <template v-else-if="v.type === 'number'">
            <span>{{ nameOf(v) }}</span>
            <InputNumber
              :model-value="typeof values[v.id] === 'number' ? (values[v.id] as number) : ((v.default as number) ?? 0)"
              :use-grouping="false"
              :aria-label="nameOf(v)"
              :disabled="busy"
              size="small"
              @blur="(e: { value: string }) => setNumber(v, parsed(e.value))"
            />
          </template>
          <span v-else>{{ nameOf(v) }} : {{ values[v.id] ?? '—' }}</span>
        </li>
      </ul>
    </section>
  </div>
</template>

<style scoped>
.sheet {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
}
h3 {
  margin: 0 0 0.5rem;
  font-size: 1rem;
}
ul {
  list-style: none;
  margin: 0;
  padding: 0;
}
.gold {
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
  max-width: 12rem;
}
.flags {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr));
  gap: 0.35rem 1rem;
}
label {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  cursor: pointer;
}
.rows li {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  padding: 0.2rem 0;
  max-width: 40rem;
}
.cards {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(11rem, 100%), 1fr));
  gap: 0.3rem 1rem;
}
details {
  margin: 0.3rem 0;
}
summary {
  cursor: pointer;
  margin-bottom: 0.3rem;
}
.suggest {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem;
  margin-bottom: 0.5rem;
}
.other {
  display: block;
  margin-top: 0.4rem;
}
.card {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  margin-top: 0.4rem;
}
.wide {
  width: min(40rem, 100%);
}
small,
.muted {
  color: var(--p-text-muted-color);
}
</style>
