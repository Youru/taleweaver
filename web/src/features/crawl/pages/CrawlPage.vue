<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import Button from 'primevue/button'
import Card from 'primevue/card'
import Message from 'primevue/message'
import ProgressSpinner from 'primevue/progressspinner'
import Tag from 'primevue/tag'
import NewCompanyDialog from '../components/NewCompanyDialog.vue'
import { useCompanies, useImportCompany } from '../api/queries'
import type { CompanyView } from '../api/types'
import { insignia } from '../lib/company'

/** Screen 1 of crawl-spec §3 bis: the companies. Every Crawl contract is played by one. */
const { t, d } = useI18n()
const router = useRouter()
const companies = useCompanies()
const creating = ref(false)
const showArchived = ref(false)
const shown = computed(() => (companies.data.value ?? []).filter((c) => showArchived.value || c.status !== 'archived'))
const archivedCount = computed(() => (companies.data.value ?? []).filter((c) => c.status === 'archived').length)

const importing = useImportCompany()
const fileInput = ref<HTMLInputElement | null>(null)

function open(company: CompanyView) {
  creating.value = false
  void router.push({ name: 'company', params: { id: company.company.id } })
}

async function importFile(event: Event) {
  const file = (event.target as HTMLInputElement).files?.[0]
  if (!file) return
  try {
    importing.mutate(JSON.parse(await file.text()) as unknown, { onSuccess: open })
  } finally {
    if (fileInput.value) fileInput.value.value = ''
  }
}
</script>

<template>
  <main class="crawl">
    <header class="head">
      <div>
        <h1>{{ t('crawl.title') }}</h1>
        <p class="hint">{{ t('crawl.tagline') }}</p>
      </div>
      <div class="actions">
        <Button icon="pi pi-plus" :label="t('crawl.newCompany')" @click="creating = true" />
        <Button
          icon="pi pi-upload"
          :label="t('crawl.import')"
          severity="secondary"
          :loading="importing.isPending.value"
          @click="fileInput?.click()"
        />
        <input ref="fileInput" type="file" accept="application/json,.json" hidden @change="importFile" />
      </div>
    </header>
    <Message v-if="importing.error.value" severity="error">{{ importing.error.value.message }}</Message>

    <ProgressSpinner v-if="companies.isPending.value" :aria-label="t('common.loading')" />
    <Message v-else-if="companies.isError.value" severity="error">
      {{ t('common.error', { message: companies.error.value?.message ?? '' }) }}
    </Message>
    <section v-else-if="!companies.data.value?.length" class="empty">
      <p v-for="line in ['1', '2', '3']" :key="line">{{ t(`crawl.explain.${line}`) }}</p>
      <Button icon="pi pi-plus" :label="t('crawl.newCompany')" @click="creating = true" />
    </section>
    <div v-else class="cards">
      <Card v-for="company in shown" :key="company.id" class="company">
        <template #title>
          <span class="insignia" :aria-label="t('crawl.rank', { rank: company.rank })">{{
            insignia(company.rank)
          }}</span>
          {{ company.name }}
        </template>
        <template #subtitle>
          {{ t('crawl.rank', { rank: company.rank }) }} · {{ t(`crawl.rules.${company.rule}`) }}
          <Tag v-if="company.status !== 'active'" :value="t(`crawl.status.${company.status}`)" severity="secondary" />
          <Tag v-if="company.currentGame" :value="t('crawl.inContract')" severity="info" />
        </template>
        <template #content>
          <p>{{ company.adventurers.length ? company.adventurers.join(', ') : t('crawl.noAdventurer') }}</p>
          <p class="hint">
            {{ t('crawl.gold', { gold: company.gold }) }} ·
            {{ t('crawl.record', { won: company.successes, lost: company.failures }) }} ·
            {{ d(new Date(company.updatedAt), 'short') }}
          </p>
        </template>
        <template #footer>
          <Button
            :label="t('crawl.resume')"
            :aria-label="t('crawl.resumeCompany', { name: company.name })"
            icon="pi pi-arrow-right"
            @click="router.push({ name: 'company', params: { id: company.id } })"
          />
        </template>
      </Card>
    </div>
    <Button
      v-if="archivedCount"
      :label="showArchived ? t('crawl.hideArchived') : t('crawl.showArchived', { n: archivedCount })"
      text
      size="small"
      class="archived"
      @click="showArchived = !showArchived"
    />

    <NewCompanyDialog :visible="creating" @close="creating = false" @created="open" />
  </main>
</template>

<style scoped>
.crawl {
  padding: 1rem;
  display: grid;
  gap: 1rem;
  max-width: 1100px;
  margin: 0 auto;
}
.head {
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
  align-items: flex-end;
  gap: 1rem;
}
.head h1 {
  margin: 0;
}
.actions {
  display: flex;
  gap: 0.5rem;
}
.hint {
  margin: 0.25rem 0 0;
  color: var(--p-text-muted-color);
}
.empty p {
  margin: 0 0 0.5rem;
}
.cards {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(18rem, 1fr));
  gap: 1rem;
}
.company p {
  margin: 0;
}
.insignia {
  color: var(--p-primary-color);
  letter-spacing: -0.1em;
  margin-right: 0.35rem;
}
.archived {
  justify-self: start;
}
</style>
