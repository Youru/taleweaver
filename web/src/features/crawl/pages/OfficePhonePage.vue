<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import Button from 'primevue/button'
import Message from 'primevue/message'
import Tag from 'primevue/tag'
import { storedSeat } from '@/features/room/lib/seatStorage'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { officePhoneApi } from '../api/officeApi'

/** A phone at the Vanguard's office (crawl-spec C8): the board of contracts, and a vote. Nothing hidden is sent. */
const props = defineProps<{ code: string }>()
const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const client = useQueryClient()
const seat = storedSeat(props.code)
const key = computed(() => ['office-phone', props.code])
const view = useQuery({
  queryKey: key,
  queryFn: ({ signal }) => officePhoneApi.view(props.code, seat!.token, signal),
  enabled: !!seat,
  // The others' votes come in without a push: read again every few seconds
  refetchInterval: 3000,
})
const vote = useMutation({
  mutationFn: (scenario: string | null) => officePhoneApi.vote(props.code, seat!.token, scenario),
  onSuccess: (next) => client.setQueryData(key.value, next),
})
const votes = (scenario: string) => view.data.value?.tally.find((v) => v.scenario === scenario)?.votes ?? 0
</script>

<template>
  <main class="office-phone">
    <Message v-if="!seat" severity="warn">{{ t('crawl.phone.noSeat') }}</Message>
    <Message v-else-if="view.isError.value" severity="error">{{ view.error.value?.message }}</Message>
    <template v-else-if="view.data.value">
      <header>
        <h1>{{ view.data.value.company }}</h1>
        <p class="hint">{{ t('crawl.rank', { rank: view.data.value.rank }) }}</p>
      </header>
      <Message v-if="view.data.value.inContract" severity="info">{{ t('crawl.phone.inContract') }}</Message>
      <p v-else class="hint">{{ t('crawl.phone.vote') }}</p>
      <ul class="board">
        <li
          v-for="card in view.data.value.board"
          :key="card.scenario"
          :class="{ mine: view.data.value.myVote === card.scenario }"
        >
          <div>
            <strong>{{ pick(card.title, language) }}</strong>
            <span class="hint">
              {{ t('crawl.office.encounters', { n: card.encounters }) }} ·
              {{ t('crawl.office.minutes', { n: card.minutes }) }}
              <template v-if="card.lootLevel"> · {{ t(`crawl.loot.${card.lootLevel}`, card.lootLevel) }}</template>
              <template v-if="card.code != null"> · {{ t('crawl.generatedCard', { code: card.code }) }}</template>
              <template v-if="card.roundLimit"> · {{ t('crawl.roundLimit', { n: card.roundLimit }) }}</template>
            </span>
            <Tag v-if="card.affix" :value="t(`crawl.affix.${card.affix}`)" severity="warn" />
            <Tag v-if="card.done" :value="t('crawl.office.done')" severity="success" />
          </div>
          <span class="count" :aria-label="t('crawl.phone.votes', { n: votes(card.scenario) })">{{
            votes(card.scenario)
          }}</span>
          <Button
            v-if="view.data.value.myVote === card.scenario"
            :label="t('crawl.phone.unvote')"
            severity="secondary"
            size="small"
            :disabled="vote.isPending.value"
            @click="vote.mutate(null)"
          />
          <Button
            v-else
            :label="t('crawl.phone.choose')"
            size="small"
            :disabled="vote.isPending.value || view.data.value.inContract"
            @click="vote.mutate(card.scenario)"
          />
        </li>
      </ul>
      <Message v-if="vote.error.value" severity="error">{{ vote.error.value.message }}</Message>
    </template>
  </main>
</template>

<style scoped>
.office-phone {
  padding: 1rem;
  display: grid;
  gap: 0.75rem;
  max-width: 32rem;
  margin: 0 auto;
}
h1 {
  margin: 0;
}
.hint {
  margin: 0;
  color: var(--p-text-muted-color);
}
.board {
  list-style: none;
  padding: 0;
  margin: 0;
  display: grid;
  gap: 0.5rem;
}
.board li {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.6rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: 0.5rem;
}
.board li.mine {
  border-color: var(--p-primary-color);
}
.board li div {
  flex: 1;
  display: flex;
  flex-direction: column;
}
.count {
  font-size: 1.3rem;
  font-weight: 700;
}
</style>
