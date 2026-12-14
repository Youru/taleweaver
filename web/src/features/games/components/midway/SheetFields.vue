<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import InputNumber from 'primevue/inputnumber'
import MultiSelect from 'primevue/multiselect'
import ToggleSwitch from 'primevue/toggleswitch'
import { useDisciplines } from '@/features/catalog'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import type { AdventurerSheet } from '../../api/preparation'
import type { AdventurerState } from '../../api/types'
import { itemIds, unspentXp } from '../../lib/midway'
import ItemIdsEditor from './ItemIdsEditor.vue'

/** One adventurer's paper sheet, copied by the GM or by their player (midway-start-spec §3.3, §3.6). */
const props = defineProps<{ member: AdventurerState; busy?: boolean }>()
const emit = defineEmits<{ change: [sheet: AdventurerSheet] }>()

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const disciplineCatalog = useDisciplines()
const TREES = ['assemblage', 'cruor', 'martial', 'sanctus', 'subterfuge', 'story']
/** Grouped by tree, then by cost (level, then name), so a card is found where it sits on the sheet. */
const disciplines = computed(() => {
  const all = (disciplineCatalog.data.value ?? []).filter((d) => d.tree !== 'familiar' && d.tree !== 'exalted')
  const name = (d: (typeof all)[number]) => pick(d.name, language.value) || d.id
  const trees = [...TREES, ...new Set(all.map((d) => d.tree).filter((tree) => !TREES.includes(tree)))]
  return trees
    .map((tree) => ({
      label: t(`storyRound.trees.${tree}`),
      items: all
        .filter((d) => d.tree === tree)
        .sort(
          (a, b) => (a.cost ?? 0) - (b.cost ?? 0) || (a.level ?? 0) - (b.level ?? 0) || name(a).localeCompare(name(b)),
        )
        .map((d) => ({ value: d.id, label: d.cost != null ? `${name(d)} · ${d.cost} XP` : name(d) })),
    }))
    .filter((group) => group.items.length)
})

const send = (sheet: Omit<AdventurerSheet, 'adventurer'>) => emit('change', { adventurer: props.member.name, ...sheet })

function setXp(text: string) {
  const xp = text.trim() === '' ? 0 : Number(text.replace(/\s/g, ''))
  if (Number.isFinite(xp) && xp !== unspentXp(props.member)) send({ xp })
}
</script>

<template>
  <div class="sheet">
    <div class="field">
      <label :for="`xp-${member.name}`">{{ t('midway.xp') }}</label>
      <InputNumber
        :input-id="`xp-${member.name}`"
        :model-value="unspentXp(member)"
        :min="0"
        :use-grouping="false"
        :disabled="busy"
        size="small"
        @blur="(e: { value: string }) => setXp(e.value)"
      />
    </div>
    <div class="field">
      <span class="label">{{ t('midway.disciplines') }}</span>
      <MultiSelect
        :model-value="(member.disciplines ?? []).map((d) => d.id)"
        :options="disciplines"
        option-label="label"
        option-value="value"
        option-group-label="label"
        option-group-children="items"
        filter
        display="chip"
        :placeholder="t('preparation.nothing')"
        :aria-label="t('preparation.trainFor', { name: member.name })"
        :disabled="busy"
        size="small"
        @update:model-value="(ids: string[]) => send({ disciplines: ids })"
      />
    </div>
    <ItemIdsEditor
      :ids="itemIds(member.equipped)"
      :label="t('midway.equipped')"
      :busy="busy"
      @change="(ids) => send({ equipped: ids })"
    />
    <ItemIdsEditor
      :ids="itemIds(member.pack)"
      :label="t('midway.pack')"
      :busy="busy"
      @change="(ids) => send({ pack: ids })"
    />
    <label class="line">
      <ToggleSwitch
        :model-value="!!member.injured"
        :disabled="busy"
        @update:model-value="(on: boolean) => send({ injured: on })"
      />
      <span>{{ t('midway.injured') }}</span>
    </label>
    <label class="line">
      <ToggleSwitch
        :model-value="!!member.unselectable"
        :disabled="busy"
        @update:model-value="(on: boolean) => send({ unselectable: on })"
      />
      <span>{{ t('midway.unselectable') }}</span>
    </label>
  </div>
</template>

<style scoped>
.sheet {
  display: flex;
  flex-direction: column;
  gap: 0.6rem;
  min-width: 0;
}
.field {
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
}
.label,
.field > label {
  font-weight: 600;
  font-size: 0.9rem;
}
.line {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  cursor: pointer;
}
</style>
