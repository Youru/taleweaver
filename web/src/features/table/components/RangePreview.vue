<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import type { RangedTarget } from '@/features/ai'
import { useItems } from '@/features/catalog'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import type { RangedWeapon } from '../lib/rangePreview'

/** The Ranged Attack preview of the selected adventurer: its Range, and the opponents it may target. */
const props = defineProps<{
  weapons: RangedWeapon[]
  targets: RangedTarget[]
  nameOf: (id: string) => string
}>()
const shown = defineModel<boolean>('shown', { required: true })

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const items = useItems()

const listed = computed(() =>
  props.weapons
    .map((w) => `${pick(items.data.value?.find((i) => i.id === w.item)?.name, language.value) || w.item} (${w.range})`)
    .join(', '),
)
</script>

<template>
  <div class="range-preview">
    <div class="head">
      <span class="pi pi-bullseye" aria-hidden="true" />
      <strong>{{ t('table.range.value', { value: props.weapons[0]?.range }) }}</strong>
      <Button
        :icon="shown ? 'pi pi-eye' : 'pi pi-eye-slash'"
        text
        rounded
        size="small"
        :aria-label="shown ? t('table.range.hide') : t('table.range.show')"
        :title="shown ? t('table.range.hide') : t('table.range.show')"
        :aria-pressed="shown"
        @click="shown = !shown"
      />
    </div>
    <template v-if="shown">
      <p class="note">{{ listed }}</p>
      <ul v-if="targets.length" class="targets">
        <li v-for="target in targets" :key="target.id">
          {{ nameOf(target.id) }}
          <span class="note">
            {{ t('table.range.at', { range: target.range })
            }}<template v-if="target.penalty">, {{ t('table.range.penalty', { penalty: target.penalty }) }}</template>
          </span>
        </li>
      </ul>
      <p v-else class="note">{{ t('table.range.none') }}</p>
      <p class="note">{{ t('table.range.check') }}</p>
    </template>
  </div>
</template>

<style scoped>
.range-preview {
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
  padding-top: 0.4rem;
  border-top: 1px solid var(--p-content-border-color);
  font-size: 0.85rem;
}
.head {
  display: flex;
  align-items: center;
  gap: 0.4rem;
}
.head .p-button {
  margin-left: auto;
}
.note {
  margin: 0;
  color: var(--p-text-muted-color);
  font-size: 0.78rem;
}
.targets {
  margin: 0;
  padding-left: 1.1rem;
}
</style>
