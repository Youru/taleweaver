<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import Checkbox from 'primevue/checkbox'
import type { CompanyOptions } from '../api/types'

/** The palier C options of a company (crawl-spec C2, C3, C6), all off by default. */
const options = defineModel<CompanyOptions>({ required: true })
defineProps<{ disabled?: boolean }>()
const { t } = useI18n()
const keys = ['deadline', 'returnEarly', 'affixes', 'generated'] as const

function toggle(key: (typeof keys)[number], value: boolean) {
  options.value = { ...options.value, [key]: value }
}
</script>

<template>
  <fieldset class="options">
    <legend>{{ t('crawl.options.title') }}</legend>
    <div v-for="key in keys" :key="key" class="option">
      <Checkbox
        :input-id="`company-option-${key}`"
        :model-value="!!options[key]"
        binary
        :disabled="disabled"
        @update:model-value="(v: boolean) => toggle(key, v)"
      />
      <div>
        <label :for="`company-option-${key}`">{{ t(`crawl.options.${key}`) }}</label>
        <p class="hint">{{ t(`crawl.options.${key}Hint`) }}</p>
      </div>
    </div>
    <p class="hint">{{ t('crawl.options.hint') }}</p>
  </fieldset>
</template>

<style scoped>
.options {
  display: grid;
  gap: 0.5rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: 6px;
  padding: 0.5rem 0.75rem;
  margin: 0;
}
.option {
  display: flex;
  gap: 0.5rem;
  align-items: flex-start;
}
.hint {
  margin: 0;
  color: var(--p-text-muted-color);
  font-size: 0.85rem;
}
</style>
