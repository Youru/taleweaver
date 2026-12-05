<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import InputNumber from 'primevue/inputnumber'
import { useDisciplines, useItems } from '@/features/catalog'
import type { MovementPart } from '@/features/games'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'

/** The controls of the movement preview: show it, and what changes the selected figure's Movement. */
const props = defineProps<{
  base: { value: number; parts: MovementPart[] } | undefined
  /** SP the adventurer may spend beyond the Move Action; none for others. */
  spLeft: number
  adventurer: boolean
  total: number
  withSp: number
}>()
const shown = defineModel<boolean>('shown', { required: true })
const extraSp = defineModel<number>('extraSp', { required: true })
const bonus = defineModel<number>('bonus', { required: true })
const flight = defineModel<boolean>('flight', { required: true })

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const items = useItems()
const disciplines = useDisciplines()

const nameOf = (part: MovementPart) => {
  const found =
    part.source === 'item'
      ? items.data.value?.find((i) => i.id === part.id)
      : part.source === 'discipline'
        ? disciplines.data.value?.find((d) => d.id === part.id)
        : undefined
  return found ? pick(found.name, language.value) : t(`table.move.${part.source}`)
}
const breakdown = computed(() =>
  (props.base?.parts ?? []).map((p, i) => `${i && p.value >= 0 ? '+' : ''}${p.value} ${nameOf(p)}`).join(' '),
)
</script>

<template>
  <div class="move-preview">
    <Button
      :label="shown ? t('table.move.hide') : t('table.move.show')"
      icon="pi pi-arrows-alt"
      size="small"
      :severity="shown ? 'info' : 'secondary'"
      @click="shown = !shown"
    />
    <template v-if="shown">
      <p v-if="!base" class="note">{{ t('table.move.unknown') }}</p>
      <template v-else>
        <p class="value">
          <strong>{{ t('table.move.value', { value: extraSp ? `${total} → ${withSp}` : total }) }}</strong>
          <span class="parts">{{ breakdown }}</span>
        </p>
        <label v-if="adventurer" class="row">
          <span>{{ t('table.move.sp') }}</span>
          <InputNumber
            v-model="extraSp"
            show-buttons
            button-layout="horizontal"
            increment-button-icon="pi pi-plus"
            decrement-button-icon="pi pi-minus"
            :min="0" :max="spLeft"
            size="small"
          />
        </label>
        <label class="row">
          <span>{{ t('table.move.bonus') }}</span>
          <InputNumber
            v-model="bonus"
            show-buttons
            button-layout="horizontal"
            increment-button-icon="pi pi-plus"
            decrement-button-icon="pi pi-minus"
            :min="-20" :max="20"
            size="small"
          />
        </label>
        <label class="row check">
          <Checkbox v-model="flight" binary />
          <span>{{ t('table.move.flight') }}</span>
        </label>
        <p class="note">{{ t('table.move.legend') }}</p>
      </template>
    </template>
  </div>
</template>

<style scoped>
.move-preview {
  display: flex;
  flex-direction: column;
  gap: 0.35rem;
  padding: 0.5rem;
  width: 14rem;
  border-radius: 8px;
  background: var(--p-content-background);
  box-shadow: 0 2px 8px rgb(0 0 0 / 0.35);
  font-size: 0.85rem;
}
.value {
  margin: 0;
  display: flex;
  flex-direction: column;
}
.parts,
.note {
  margin: 0;
  color: var(--p-text-muted-color);
  font-size: 0.78rem;
}
.row {
  display: flex;
  flex-direction: column;
  gap: 0.2rem;
}
.row.check {
  flex-direction: row;
  align-items: center;
  gap: 0.5rem;
}
.row :deep(.p-inputnumber) {
  width: 100%;
}
.row :deep(.p-inputnumber-input) {
  width: 100%;
  min-width: 0;
  text-align: center;
}
</style>
