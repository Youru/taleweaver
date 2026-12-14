<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import { assetUrl } from '@/shared/api/assets'
import type { AdventurerSheet, PartyPreparation, PreparationCommand } from '../../api/preparation'
import type { AdventurerState, CampaignState } from '../../api/types'
import { notChosen } from '../../lib/preparation'
import SheetFields from './SheetFields.vue'

/** The adventurers of the sheet, unlocked ones included, and the Active Group (midway-start-spec §3.3). */
const props = defineProps<{ preparation: PartyPreparation; campaign: CampaignState; busy?: boolean }>()
const emit = defineEmits<{ command: [command: PreparationCommand] }>()

const { t } = useI18n()
const party = computed(() => props.campaign.party)
const full = computed(() => party.value.length >= props.preparation.max)
const offered = computed(() => notChosen(props.preparation))
const imageOf = (name: string) => props.preparation.adventurers.find((a) => a.name === name)?.image

const send = (sheet: AdventurerSheet) => emit('command', { type: 'adventurerSheet', sheet })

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
        <SheetFields :member="member" :busy="busy" @change="send" />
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
