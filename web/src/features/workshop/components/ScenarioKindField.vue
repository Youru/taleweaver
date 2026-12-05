<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import SelectButton from 'primevue/selectbutton'
import InputNumber from 'primevue/inputnumber'
import { SCENARIO_KINDS, type ScenarioKind } from '../lib/kinds'

/**
 * What a scenario is (a followed story, a standalone adventure, a Bounty, a Crawl), a Bounty's
 * difficulty (the Story Rounds offer the Bounties up to the difficulty they print) and a Crawl's Rank.
 */
const props = defineProps<{ id: string; kind?: string; difficulty?: number; rank?: number }>()
/** One change for all, so that a parent never sees the kind and its difficulty or Rank out of step. */
const emit = defineEmits<{ change: [value: { kind: string; difficulty?: number; rank?: number }] }>()

const { t } = useI18n()
const options = computed(() => SCENARIO_KINDS.map((k) => ({ value: k, label: t(`workshop.kinds.${k}`) })))
function choose(value: ScenarioKind | null) {
  if (!value) return
  // Only a Bounty has a difficulty, only a Crawl a Rank
  emit(
    'change',
    value === 'bounty'
      ? { kind: value, difficulty: props.difficulty ?? 1 }
      : value === 'crawl'
        ? { kind: value, rank: props.rank ?? 1 }
        : { kind: value },
  )
}
</script>

<template>
  <div class="kind-field">
    <span :id="`${props.id}-label`" class="label">{{ t('workshop.kindLabel') }}</span>
    <SelectButton
      :model-value="props.kind"
      :options="options"
      option-label="label"
      option-value="value"
      option-disabled="disabled"
      :allow-empty="false"
      :aria-labelledby="`${props.id}-label`"
      @update:model-value="choose"
    />
    <p v-if="props.kind" class="hint">{{ t(`workshop.kindHints.${props.kind}`, '') }}</p>
    <template v-if="props.kind === 'bounty'">
      <label :for="`${props.id}-difficulty`" class="label">{{ t('workshop.difficulty') }}</label>
      <InputNumber
        :model-value="props.difficulty ?? 1"
        :input-id="`${props.id}-difficulty`"
        :min="1"
        :max="5"
        show-buttons
        :allow-empty="false"
        @update:model-value="(n: number) => emit('change', { kind: 'bounty', difficulty: n })"
      />
    </template>
    <template v-if="props.kind === 'crawl'">
      <label :for="`${props.id}-rank`" class="label">{{ t('workshop.rank') }}</label>
      <InputNumber
        :model-value="props.rank ?? 1"
        :input-id="`${props.id}-rank`"
        :min="1"
        :max="7"
        show-buttons
        :allow-empty="false"
        @update:model-value="(n: number) => emit('change', { kind: 'crawl', rank: n })"
      />
    </template>
  </div>
</template>

<style scoped>
.kind-field {
  display: flex;
  flex-direction: column;
  gap: 0.35rem;
  align-items: flex-start;
}
.kind-field :deep(.p-selectbutton) {
  flex-wrap: wrap;
}
.label {
  font-size: 0.85rem;
  font-weight: 600;
}
.hint {
  margin: 0;
  font-size: 0.85rem;
  color: var(--p-text-muted-color);
}
</style>
