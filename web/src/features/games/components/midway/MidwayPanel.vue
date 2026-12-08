<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Message from 'primevue/message'
import Tab from 'primevue/tab'
import TabList from 'primevue/tablist'
import TabPanel from 'primevue/tabpanel'
import TabPanels from 'primevue/tabpanels'
import Tabs from 'primevue/tabs'
import type { Scenario } from '@/features/scenarios'
import type { PartyPreparation, PreparationCommand } from '../../api/preparation'
import type { CampaignState } from '../../api/types'
import { useErrorText } from '../../lib/useErrorText'
import MidwayEntry from './MidwayEntry.vue'
import MidwayPartyTab from './MidwayPartyTab.vue'
import MidwaySheetTab from './MidwaySheetTab.vue'

/**
 * A game started midway (midway-start-spec §3): the step where the party stopped, the Adventure Sheet and the party,
 * copied from paper; then the party enters the step as if it had come there.
 */
const props = defineProps<{
  preparation: PartyPreparation
  campaign: CampaignState
  scenario: Scenario | undefined
  busy: boolean
}>()
const emit = defineEmits<{ command: [command: PreparationCommand] }>()

const { t, te } = useI18n()
const { ofCode } = useErrorText()
const tab = ref('entry')
const missing = computed(() => ofCode(props.preparation.missing) ?? props.preparation.missing)
const notices = computed(() =>
  (props.preparation.notices ?? []).map((code) => {
    const key = `midway.notices.${code.replace('.', '_')}`
    return te(key) ? t(key) : code
  }),
)
</script>

<template>
  <section class="midway" aria-labelledby="midway-title">
    <header>
      <div>
        <h2 id="midway-title">{{ t('midway.title') }}</h2>
        <p class="hint">{{ t('midway.hint') }}</p>
      </div>
      <Button
        icon="pi pi-flag"
        :label="t('midway.setOut')"
        :disabled="busy || !!preparation.missing"
        @click="emit('command', { type: 'setOut' })"
      />
    </header>
    <Message v-if="missing" severity="info" size="small">{{ missing }}</Message>
    <Message v-for="notice in notices" :key="notice" severity="warn" size="small">{{ notice }}</Message>

    <Tabs v-model:value="tab">
      <TabList>
        <Tab value="entry"><i class="pi pi-bookmark" /> {{ t('midway.tabs.entry') }}</Tab>
        <Tab value="sheet"><i class="pi pi-file" /> {{ t('midway.tabs.sheet') }}</Tab>
        <Tab value="party"> <i class="pi pi-users" /> {{ t('midway.tabs.party', { n: campaign.party.length }) }} </Tab>
      </TabList>
      <TabPanels>
        <TabPanel value="entry">
          <MidwayEntry
            v-if="scenario"
            :scenario="scenario"
            :preparation="preparation"
            :busy="busy"
            @command="(c) => emit('command', c)"
          />
        </TabPanel>
        <TabPanel value="sheet">
          <MidwaySheetTab
            v-if="scenario"
            :scenario="scenario"
            :campaign="campaign"
            :entry-node="preparation.entryNode"
            :busy="busy"
            @command="(c) => emit('command', c)"
          />
        </TabPanel>
        <TabPanel value="party">
          <MidwayPartyTab
            :preparation="preparation"
            :campaign="campaign"
            :busy="busy"
            @command="(c) => emit('command', c)"
          />
        </TabPanel>
      </TabPanels>
    </Tabs>
  </section>
</template>

<style scoped>
.midway {
  width: min(78rem, 100%);
  margin: 0 auto;
  padding: 1rem;
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  overflow-y: auto;
  min-height: 0;
}
header {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  flex-wrap: wrap;
  gap: 0.75rem;
}
h2 {
  margin: 0;
}
.hint {
  margin: 0.3rem 0 0;
  color: var(--p-text-muted-color);
}
</style>
