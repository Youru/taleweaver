<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Select from 'primevue/select'
import { useItems } from '@/features/catalog'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { counted } from '../../lib/preparation'

/** A list of item cards copied from the sheet: each copy counts, one is added or taken away at a time. */
const props = defineProps<{ ids: string[]; label: string; busy?: boolean }>()
const emit = defineEmits<{ change: [ids: string[]] }>()

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const items = useItems()
const nameOf = (id: string) => pick(items.data.value?.find((i) => i.id === id)?.name, language.value) || id
const options = computed(() =>
  (items.data.value ?? [])
    .map((i) => ({ value: i.id, label: pick(i.name, language.value) || i.id }))
    .sort((a, b) => a.label.localeCompare(b.label)),
)
const rows = computed(() => counted(props.ids))

function remove(id: string) {
  const index = props.ids.lastIndexOf(id)
  emit(
    'change',
    props.ids.filter((_, i) => i !== index),
  )
}
</script>

<template>
  <div class="items">
    <span class="label">{{ label }}</span>
    <ul v-if="rows.length">
      <li v-for="row in rows" :key="row.id">
        <span>{{ row.count > 1 ? `${row.count} × ${nameOf(row.id)}` : nameOf(row.id) }}</span>
        <Button
          icon="pi pi-times"
          text
          rounded
          size="small"
          severity="secondary"
          :aria-label="t('midway.removeItem', { name: nameOf(row.id) })"
          :disabled="busy"
          @click="remove(row.id)"
        />
      </li>
    </ul>
    <Select
      :model-value="null"
      :options="options"
      option-label="label"
      option-value="value"
      filter
      :placeholder="t('midway.addItem')"
      :aria-label="`${label} : ${t('midway.addItem')}`"
      :disabled="busy"
      size="small"
      @update:model-value="(id: string | null) => id && emit('change', [...ids, id])"
    />
  </div>
</template>

<style scoped>
.items {
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
}
.label {
  font-weight: 600;
  font-size: 0.9rem;
}
ul {
  list-style: none;
  margin: 0;
  padding: 0;
}
li {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.3rem;
}
</style>
