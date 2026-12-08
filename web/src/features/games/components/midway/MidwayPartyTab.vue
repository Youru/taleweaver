<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import InputNumber from 'primevue/inputnumber'
import MultiSelect from 'primevue/multiselect'
import ToggleSwitch from 'primevue/toggleswitch'
import { useDisciplines } from '@/features/catalog'
import { assetUrl } from '@/shared/api/assets'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import type { AdventurerSheet, PartyPreparation, PreparationCommand } from '../../api/preparation'
import type { AdventurerState, CampaignState } from '../../api/types'
import { itemIds, unspentXp } from '../../lib/midway'
import { notChosen } from '../../lib/preparation'
import ItemIdsEditor from './ItemIdsEditor.vue'

/** The adventurers of the sheet, unlocked ones included, and the Active Group (midway-start-spec §3.3). */
const props = defineProps<{ preparation: PartyPreparation; campaign: CampaignState; busy?: boolean }>()
const emit = defineEmits<{ command: [command: PreparationCommand] }>()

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
        .sort((a, b) => (a.cost ?? 0) - (b.cost ?? 0) || (a.level ?? 0) - (b.level ?? 0) || name(a).localeCompare(name(b)))
        .map((d) => ({ value: d.id, label: d.cost != null ? `${name(d)} · ${d.cost} XP` : name(d) })),
    }))
    .filter((group) => group.items.length)
})

const party = computed(() => props.campaign.party)
const full = computed(() => party.value.length >= props.preparation.max)
const offered = computed(() => notChosen(props.preparation))
const imageOf = (name: string) => props.preparation.adventurers.find((a) => a.name === name)?.image

const send = (sheet: AdventurerSheet) => emit('command', { type: 'adventurerSheet', sheet })

function setXp(member: AdventurerState, text: string) {
  const xp = text.trim() === '' ? 0 : Number(text.replace(/\s/g, ''))
  if (Number.isFinite(xp) && xp !== unspentXp(member)) send({ adventurer: member.name, xp })
}

/** The Active Group as the GM marks it; none marked: everybody who can come (rulebook p. 11). */
const active = computed(() => props.campaign.activeGroup ?? [])
const canCome = (member: AdventurerState) => !member.injured && !member.unselectable
function setActive(name: string, on: boolean) {
  const adventurers = on ? [...active.value, name] : active.value.filter((n) => n !== name)
  emit('command', { type: 'activeGroup', adventurers })
}
</script>

<template>
  <div class="party">
    <p class="count">{{ t('preparation.count', { n: party.length, max: preparation.max }) }}</p>
    <ul v-if="party.length" class="members">
      <li v-for="member in party" :key="member.name" class="member">
        <div class="head">
          <img v-if="imageOf(member.name)" :src="assetUrl(imageOf(member.name), 160)" alt="" />
          <h3>{{ member.name }}</h3>
          <Button
            icon="pi pi-times"
            text
            rounded
            severity="secondary"
            :aria-label="t('preparation.remove', { name: member.name })"
            :disabled="busy"
            @click="emit('command', { type: 'remove', adventurer: member.name })"
          />
        </div>
        <label class="line">
          <Checkbox
            binary
            :model-value="active.includes(member.name)"
            :aria-label="`${member.name} : ${t('midway.active')}`"
            :disabled="busy || !canCome(member)"
            @update:model-value="(on: boolean) => setActive(member.name, on)"
          />
          <span>{{ t('midway.active') }}</span>
        </label>
        <div class="field">
          <label :for="`xp-${member.name}`">{{ t('midway.xp') }}</label>
          <InputNumber
            :input-id="`xp-${member.name}`"
            :model-value="unspentXp(member)"
            :min="0"
            :use-grouping="false"
            :disabled="busy"
            size="small"
            @blur="(e: { value: string }) => setXp(member, e.value)"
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
            @update:model-value="(ids: string[]) => send({ adventurer: member.name, disciplines: ids })"
          />
        </div>
        <ItemIdsEditor
          :ids="itemIds(member.equipped)"
          :label="t('midway.equipped')"
          :busy="busy"
          @change="(ids) => send({ adventurer: member.name, equipped: ids })"
        />
        <ItemIdsEditor
          :ids="itemIds(member.pack)"
          :label="t('midway.pack')"
          :busy="busy"
          @change="(ids) => send({ adventurer: member.name, pack: ids })"
        />
        <label class="line">
          <ToggleSwitch
            :model-value="!!member.injured"
            :disabled="busy"
            @update:model-value="(on: boolean) => send({ adventurer: member.name, injured: on })"
          />
          <span>{{ t('midway.injured') }}</span>
        </label>
        <label class="line">
          <ToggleSwitch
            :model-value="!!member.unselectable"
            :disabled="busy"
            @update:model-value="(on: boolean) => send({ adventurer: member.name, unselectable: on })"
          />
          <span>{{ t('midway.unselectable') }}</span>
        </label>
      </li>
    </ul>

    <template v-if="!full && offered.length">
      <h3>{{ t('preparation.add') }}</h3>
      <small>{{ t('midway.addHint') }}</small>
      <ul class="offers">
        <li v-for="offer in offered" :key="offer.id">
          <button
            type="button"
            class="offer"
            :disabled="busy"
            :aria-label="t('preparation.addOne', { name: offer.name })"
            @click="send({ adventurer: offer.name })"
          >
            <img v-if="offer.image" :src="assetUrl(offer.image, 320)" alt="" loading="lazy" />
            <span>{{ offer.name }}</span>
          </button>
        </li>
      </ul>
    </template>
  </div>
</template>

<style scoped>
.party {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
}
.count {
  margin: 0;
  color: var(--p-text-muted-color);
}
h3 {
  margin: 0;
  font-size: 1rem;
}
ul {
  list-style: none;
  margin: 0;
  padding: 0;
}
.members {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr));
  gap: 0.75rem;
}
.member {
  display: flex;
  flex-direction: column;
  gap: 0.6rem;
  min-width: 0;
  padding: 0.75rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: var(--p-content-border-radius);
  background: var(--p-content-background);
}
.head {
  display: flex;
  align-items: center;
  gap: 0.5rem;
}
.head img {
  width: 3rem;
  border-radius: 0.3rem;
}
.head h3 {
  flex: 1;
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
.offers {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(9rem, 100%), 1fr));
  gap: 0.6rem;
}
.offer {
  width: 100%;
  padding: 0.3rem;
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: var(--p-content-border-radius);
  background: none;
  color: inherit;
  font: inherit;
  cursor: pointer;
}
.offer:hover {
  border-color: var(--p-primary-color);
}
.offer img {
  width: 100%;
  border-radius: 0.3rem;
}
small {
  color: var(--p-text-muted-color);
}
</style>
