<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import Message from 'primevue/message'
import SelectButton from 'primevue/selectbutton'
import ToggleSwitch from 'primevue/toggleswitch'
import { storeToRefs } from 'pinia'
import type { QuickStart } from '@/features/scenarios'
import { ApiError } from '@/shared/api/http'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { useStartGame } from '../api/queries'
import type { GameOptions, GameView } from '../api/types'
import { activeOptions, optionGroups, optionsToSend, playedByHand } from '../lib/options'

const props = defineProps<{
  /** With Quick Start presets, the scenario is played out of a campaign: one of them is chosen. */
  scenario: { id: string; title: string; quickStart?: QuickStart[] } | null
}>()
const emit = defineEmits<{ close: []; started: [game: GameView] }>()

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
watch(
  () => props.scenario,
  () => {
    options.value = {}
    optionsOpen.value = false
    midway.value = false
    presetId.value = props.scenario?.quickStart?.[0]?.id
  },
)
/** All off by default (roadmap §8.4). */
const options = ref<GameOptions>({})
const optionsOpen = ref(false)
/** Resume a game played on paper: the sheet is copied and the party enters a step (midway-start-spec). */
const midway = ref(false)
const presetId = ref<string>()
const presets = computed(() =>
  (props.scenario?.quickStart ?? []).map((p) => ({ value: p.id, label: pick(p.name, language.value) || p.id })),
)
const preset = computed(() => props.scenario?.quickStart?.find((p) => p.id === presetId.value))
const optionCount = computed(() => activeOptions(options.value).length)
const limits = computed(() =>
  [5, 4, 3].map((value) => ({ value, label: t(`options.urgencyLimit.${value}`, { n: value }) })),
)

const start = useStartGame()
const error = computed(() => {
  const value = start.error.value
  if (!(value instanceof ApiError)) return value ? String(value) : null
  const fieldErrors = Object.values(value.problem?.errors ?? {}).flat()
  return fieldErrors.length ? fieldErrors.join(' ') : value.message
})

function withStart(sent: GameOptions | undefined): GameOptions | undefined {
  if (preset.value) return { ...sent, quickStart: preset.value.id }
  return midway.value ? { ...sent, midway: true } : sent
}

function submit() {
  if (!props.scenario) return
  start.mutate(
    // Nobody named: the party is prepared within the scenario's rules, with the players (roadmap §5.2)
    { scenario: props.scenario.id, party: [], options: withStart(optionsToSend(options.value)) },
    { onSuccess: (game) => emit('started', game) },
  )
}
</script>

<template>
  <Dialog
    :visible="!!scenario"
    modal
    :header="t('start.title', { scenario: scenario?.title ?? '' })"
    :style="{ width: optionsOpen ? 'min(40rem, 95vw)' : '28rem' }"
    @update:visible="(visible: boolean) => !visible && emit('close')"
  >
    <form class="form" @submit.prevent="submit">
      <p class="next">{{ midway ? t('start.nextMidway') : t('start.next') }}</p>
      <section v-if="preset" class="quick" :aria-label="t('start.quickStart')">
        <strong>{{ t('start.quickStart') }}</strong>
        <SelectButton
          v-model="presetId"
          :options="presets"
          option-label="label"
          option-value="value"
          :allow-empty="false"
          :aria-label="t('start.quickStart')"
        />
        <ul>
          <li>{{ t('start.quickStartBudget', { xp: preset.xpPerAdventurer, gold: preset.goldPerAdventurer }) }}</li>
          <li v-for="(draw, i) in preset.draws ?? []" :key="i">{{ pick(draw.text, language) }}</li>
        </ul>
      </section>
      <label v-else class="option">
        <ToggleSwitch v-model="midway" />
        <span>
          <strong>{{ t('start.midway') }}</strong>
          <small>{{ t('start.midwayHint') }}</small>
        </span>
      </label>
      <Button
        class="more"
        :icon="optionsOpen ? 'pi pi-minus' : 'pi pi-plus'"
        :label="optionCount ? t('options.buttonCount', { n: optionCount }) : t('options.button')"
        severity="secondary"
        text
        :aria-expanded="optionsOpen"
        @click="optionsOpen = !optionsOpen"
      />
      <div v-if="optionsOpen" class="options">
        <fieldset v-for="{ group, keys } in optionGroups" :key="group">
          <legend>{{ t(`options.groups.${group}`) }}</legend>
          <template v-for="key in keys" :key="key">
            <label class="option">
              <ToggleSwitch v-model="options[key]" />
              <span>
                <strong>{{ t(`options.${key}.name`) }}</strong>
                <small>{{ t(`options.${key}.text`) }}</small>
                <small v-if="playedByHand(key)" class="by-hand">{{ t('options.byHand') }}</small>
              </span>
            </label>
            <SelectButton
              v-if="key === 'noPlayerElimination' && options.noPlayerElimination"
              :model-value="options.urgencyLimit ?? 4"
              :options="limits"
              option-label="label"
              option-value="value"
              :allow-empty="false"
              class="limit"
              @update:model-value="(value: number) => (options.urgencyLimit = value)"
            />
          </template>
        </fieldset>
      </div>
      <Message v-if="error" severity="error">{{ error }}</Message>
      <div class="buttons">
        <Button :label="t('common.cancel')" severity="secondary" text @click="emit('close')" />
        <Button
          type="submit"
          :label="midway ? t('start.prepareMidway') : t('start.prepare')"
          :loading="start.isPending.value"
        />
      </div>
    </form>
  </Dialog>
</template>

<style scoped>
.form {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
}
fieldset {
  border: none;
  padding: 0;
  margin: 0;
}
legend {
  font-weight: 600;
  margin-bottom: 0.5rem;
}
.next {
  margin: 0;
}
.quick {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.5rem;
}
.quick ul {
  margin: 0;
  padding-left: 1.2rem;
}
.more {
  align-self: flex-start;
}
.options {
  max-height: 45vh;
  overflow-y: auto;
}
.option {
  display: flex;
  gap: 0.75rem;
  padding: 0.35rem 0;
  cursor: pointer;
}
.option > :first-child {
  flex: none;
}
.option small {
  display: block;
  color: var(--p-text-muted-color);
}
.option .by-hand {
  font-style: italic;
}
.limit {
  margin: 0.25rem 0 0.5rem 3rem;
}
.buttons {
  display: flex;
  justify-content: flex-end;
  gap: 0.5rem;
}
</style>
