<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import InputNumber from 'primevue/inputnumber'
import Message from 'primevue/message'
import Select from 'primevue/select'
import type { Scenario, ScenarioNode } from '@/features/scenarios'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import type { PartyPreparation, PreparationCommand } from '../../api/preparation'
import { stepName, stepsByChapter, stepsOnPage } from '../../lib/midway'

/** Where the party stopped (midway-start-spec §3.1): a page of the book, then one of its steps. */
const props = defineProps<{ scenario: Scenario; preparation: PartyPreparation; busy?: boolean }>()
const emit = defineEmits<{ command: [command: PreparationCommand] }>()

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const entry = computed(() => props.scenario.nodes.find((n) => n.id === props.preparation.entryNode))
const page = ref<number | null>(entry.value?.page ?? null)
/** An imported game brings its step: its page with it. */
watch(entry, (node) => {
  if (node) page.value = node.page ?? null
})
const hasPages = computed(() => props.scenario.nodes.some((n) => n.page != null))
const onPage = computed(() => stepsOnPage(props.scenario.nodes, page.value))
/** The whole list shows the steps' titles: folded until asked, as a spoiler. */
const listOpen = ref(!hasPages.value)
const chapters = computed(() => stepsByChapter(props.scenario))
const chapterName = (id: string, title?: Record<string, string>) =>
  pick(title, language.value) || (id ? id : t('midway.otherSteps'))

const encounters = computed(() =>
  props.scenario.nodes
    .filter((n) => n.type === 'encounter')
    .map((n) => ({ value: n.id, label: label(n) }))
    .sort((a, b) => a.label.localeCompare(b.label, undefined, { numeric: true })),
)

function label(node: ScenarioNode) {
  const name = stepName(node, language.value)
  return node.page != null ? t('midway.pageStep', { page: node.page, name }) : name
}

const typeOf = (node: ScenarioNode) => t(`midway.types.${node.type}`, node.type)
const choose = (node: ScenarioNode) => emit('command', { type: 'entry', node: node.id })
</script>

<template>
  <div class="entry">
    <p v-if="entry" class="chosen">
      <i class="pi pi-flag" />
      {{ t('midway.entryChosen', { step: label(entry), type: typeOf(entry) }) }}
    </p>

    <div v-if="hasPages" class="page">
      <label for="midway-page">{{ t('midway.page') }}</label>
      <InputNumber
        v-model="page"
        input-id="midway-page"
        :min="1"
        :use-grouping="false"
        :placeholder="t('midway.pageHint')"
      />
    </div>
    <template v-if="hasPages && page != null">
      <Message v-if="!onPage.length" severity="warn" size="small">{{ t('midway.noStep', { page }) }}</Message>
      <ul v-else class="steps" :aria-label="t('midway.stepsOn', { page })">
        <li v-for="node in onPage" :key="node.id">
          <button
            type="button"
            class="step"
            :class="{ chosen: node.id === preparation.entryNode }"
            :aria-pressed="node.id === preparation.entryNode"
            :disabled="busy"
            @click="choose(node)"
          >
            <strong>{{ stepName(node, language) }}</strong>
            <small>{{ typeOf(node) }}</small>
          </button>
        </li>
      </ul>
    </template>

    <section class="all">
      <Button
        v-if="hasPages"
        :icon="listOpen ? 'pi pi-minus' : 'pi pi-plus'"
        :label="t('midway.allSteps')"
        severity="secondary"
        text
        :aria-expanded="listOpen"
        @click="listOpen = !listOpen"
      />
      <small v-if="hasPages && !listOpen">{{ t('midway.spoilers') }}</small>
      <template v-if="listOpen">
        <details v-for="chapter in chapters" :key="chapter.id" :open="chapters.length === 1">
          <summary>{{ chapterName(chapter.id, chapter.title) }}</summary>
          <ul class="steps">
            <li v-for="node in chapter.steps" :key="node.id">
              <button
                type="button"
                class="step"
                :class="{ chosen: node.id === preparation.entryNode }"
                :aria-pressed="node.id === preparation.entryNode"
                :disabled="busy"
                @click="choose(node)"
              >
                <strong>{{ label(node) }}</strong>
                <small>{{ typeOf(node) }}</small>
              </button>
            </li>
          </ul>
        </details>
      </template>
    </section>

    <section class="last">
      <label for="midway-last">{{ t('midway.lastEncounter') }}</label>
      <Select
        input-id="midway-last"
        :model-value="preparation.lastEncounter ?? null"
        :options="encounters"
        option-label="label"
        option-value="value"
        filter
        show-clear
        :placeholder="t('midway.lastEncounterNone')"
        :disabled="busy"
        @update:model-value="(node: string | null) => emit('command', { type: 'lastEncounter', node: node ?? null })"
      />
      <small>{{ t('midway.lastEncounterHint') }}</small>
    </section>
  </div>
</template>

<style scoped>
.entry {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}
.chosen {
  margin: 0;
  font-weight: 600;
}
.page,
.last {
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
  max-width: 28rem;
}
.steps {
  list-style: none;
  margin: 0;
  padding: 0;
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(16rem, 100%), 1fr));
  gap: 0.5rem;
}
.step {
  width: 100%;
  padding: 0.5rem 0.75rem;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.15rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: var(--p-content-border-radius);
  background: none;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.step:hover {
  border-color: var(--p-primary-color);
}
.step.chosen {
  border: 2px solid var(--p-primary-color);
}
details {
  margin: 0.4rem 0;
}
summary {
  cursor: pointer;
  font-weight: 600;
  margin-bottom: 0.4rem;
}
small {
  color: var(--p-text-muted-color);
}
.all {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
}
.all details {
  width: 100%;
}
</style>
