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
  /** Moved this turn: the range stays measured from where it began, the SP spent are settled. */
  moved?: boolean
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
    <div class="head">
      <span class="pi pi-arrows-alt" aria-hidden="true" />
      <strong v-if="base">{{ t('table.move.value', { value: extraSp ? `${total} → ${withSp}` : total }) }}</strong>
      <span v-else class="note">{{ t('table.move.unknown') }}</span>
      <Button
        v-if="base"
        :icon="shown ? 'pi pi-eye' : 'pi pi-eye-slash'"
        text
        rounded
        size="small"
        :aria-label="shown ? t('table.move.hide') : t('table.move.show')"
        :title="shown ? t('table.move.hide') : t('table.move.show')"
        :aria-pressed="shown"
        @click="shown = !shown"
      />
    </div>
    <template v-if="base && shown">
      <p class="parts">{{ breakdown }}</p>
      <div class="controls">
        <label v-if="adventurer && spLeft">
          <span>{{ t('table.move.sp') }}</span>
          <InputNumber
            v-model="extraSp"
            show-buttons
            button-layout="horizontal"
            increment-button-icon="pi pi-plus"
            decrement-button-icon="pi pi-minus"
            :min="0"
            :max="spLeft"
            :disabled="moved"
            :title="moved ? t('table.move.spSettled') : undefined"
            size="small"
          />
        </label>
        <label>
          <span>{{ t('table.move.bonus') }}</span>
          <InputNumber
            v-model="bonus"
            show-buttons
            button-layout="horizontal"
            increment-button-icon="pi pi-plus"
            decrement-button-icon="pi pi-minus"
            :min="-20"
            :max="20"
            size="small"
          />
        </label>
      </div>
      <div class="foot">
        <label class="check">
          <Checkbox v-model="flight" binary />
          <span>{{ t('table.move.flight') }}</span>
        </label>
        <span class="legend"><i class="sw" /> {{ t('table.move.within') }}</span>
        <span class="legend"><i class="sw extra" /> {{ t('table.move.withSp') }}</span>
        <span v-if="moved" class="legend">{{ t('table.move.fromStart') }}</span>
      </div>
    </template>
  </div>
</template>

<style scoped>
.move-preview {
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
.parts,
.note {
  margin: 0;
  color: var(--p-text-muted-color);
  font-size: 0.78rem;
}
.controls {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}
.controls label {
  display: flex;
  flex-direction: column;
  gap: 0.15rem;
  font-size: 0.78rem;
}
.controls :deep(.p-inputnumber) {
  width: 7rem;
}
.controls :deep(.p-inputnumber-input) {
  width: 100%;
  min-width: 0;
  text-align: center;
}
.foot {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.75rem;
  font-size: 0.78rem;
}
.check,
.legend {
  display: flex;
  align-items: center;
  gap: 0.3rem;
}
.sw {
  width: 0.9rem;
  height: 0.9rem;
  border-radius: 3px;
  background: rgb(56 189 248 / 0.35);
  border: 2px solid rgb(56 189 248 / 0.9);
}
.sw.extra {
  background: rgb(250 204 21 / 0.25);
  border: 2px dashed rgb(250 204 21 / 0.9);
}
</style>
