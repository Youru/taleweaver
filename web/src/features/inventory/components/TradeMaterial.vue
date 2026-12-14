<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Select from 'primevue/select'
import { useItemUpgrades, type CatalogItem } from '@/features/catalog'
import type { CampaignState, ItemCommand, OwnedItem } from '@/features/games'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { allItems, upgradeFits } from '../lib/inventory'

/** A Material traded in during Shop and Train (rulebook p. 28): Gold, an Item Upgrade for free, or one unlocked. */
const props = defineProps<{
  owned: OwnedItem
  campaign: CampaignState
  catalog: Map<string, CatalogItem>
  busy: boolean
}>()
const emit = defineEmits<{ command: [command: ItemCommand] }>()

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const upgrades = useItemUpgrades()

const upgrade = ref<string | null>(null)
const onto = ref<string | null>(null)
const chosen = computed(() => upgrades.data.value?.find((u) => u.id === upgrade.value))
const unlocked = computed(() => !!upgrade.value && !!props.campaign.unlockedUpgrades?.includes(upgrade.value))
const options = computed(() =>
  (upgrades.data.value ?? [])
    .map((u) => ({ value: u.id, label: `${pick(u.name, language.value)} · ${u.tags.join(', ')}` }))
    .sort((a, b) => a.label.localeCompare(b.label)),
)
/** The party's cards this Item Upgrade goes on. */
const targets = computed(() => {
  const picked = chosen.value
  if (!picked) return []
  return allItems(props.campaign).flatMap(({ owned, place }) => {
    const card = owned.item ? props.catalog.get(owned.item) : undefined
    if (!card || owned.id === props.owned.id || !upgradeFits(picked, card)) return []
    const holder = place.owner === 'stash' || place.owner === 'unassigned' ? t(`inventory.${place.owner}`) : place.owner
    return [{ value: owned.id, label: `${pick(card.name, language.value)} · ${holder}` }]
  })
})
/** Another Item Upgrade chosen: the card may no longer suit it. */
const target = computed(() => (targets.value.some((o) => o.value === onto.value) ? onto.value : null))

function trade(benefit: { upgrade?: string; onto?: string }) {
  emit('command', { type: 'tradeMaterial', id: props.owned.id, ...benefit })
}
</script>

<template>
  <section class="trade" :aria-label="t('inventory.trade.title')">
    <h4>{{ t('inventory.trade.title') }}</h4>
    <p class="hint">{{ t('inventory.trade.hint') }}</p>
    <Button
      icon="pi pi-dollar"
      :label="t('inventory.trade.gold')"
      size="small"
      severity="secondary"
      :disabled="busy"
      @click="trade({})"
    />
    <Select
      v-model="upgrade"
      :options="options"
      option-label="label"
      option-value="value"
      filter
      size="small"
      :placeholder="t('inventory.trade.upgrade')"
      :aria-label="t('inventory.trade.upgrade')"
    />
    <template v-if="upgrade">
      <Button
        icon="pi pi-unlock"
        :label="unlocked ? t('inventory.trade.alreadyUnlocked') : t('inventory.trade.unlock')"
        size="small"
        severity="secondary"
        :disabled="busy || unlocked"
        @click="trade({ upgrade })"
      />
      <div v-if="targets.length" class="row">
        <Select
          :model-value="target"
          :options="targets"
          option-label="label"
          option-value="value"
          size="small"
          class="grow"
          :placeholder="t('inventory.trade.onto')"
          :aria-label="t('inventory.trade.onto')"
          @update:model-value="(id: string | null) => (onto = id)"
        />
        <Button
          icon="pi pi-wrench"
          :label="t('inventory.trade.attach')"
          size="small"
          severity="secondary"
          :disabled="busy || !target"
          @click="target && trade({ upgrade, onto: target })"
        />
      </div>
      <p v-else class="hint">{{ t('inventory.trade.noTarget') }}</p>
    </template>
  </section>
</template>

<style scoped>
.trade {
  display: flex;
  flex-direction: column;
  gap: 0.45rem;
  padding: 0.6rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: 0.5rem;
}
h4,
.hint {
  margin: 0;
}
h4 {
  font-size: 0.9rem;
}
.hint {
  color: var(--p-text-muted-color);
  font-size: 0.8rem;
}
.row {
  display: flex;
  flex-wrap: wrap;
  gap: 0.4rem;
}
.grow {
  flex: 1;
  min-width: 10rem;
}
</style>
