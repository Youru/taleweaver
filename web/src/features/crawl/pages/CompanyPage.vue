<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Card from 'primevue/card'
import Checkbox from 'primevue/checkbox'
import InputNumber from 'primevue/inputnumber'
import InputText from 'primevue/inputtext'
import Message from 'primevue/message'
import ProgressSpinner from 'primevue/progressspinner'
import Select from 'primevue/select'
import Tag from 'primevue/tag'
import { useConfirm } from 'primevue/useconfirm'
import { useAdventurers, useItems } from '@/features/catalog'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { companiesApi } from '../api/companiesApi'
import {
  useCompany,
  useOfficeRoom,
  useDeleteCompany,
  useLaunchContract,
  useRedrawContracts,
  useUpdateCompany,
} from '../api/queries'
import type { ChronicleEntry, CompanyOptions } from '../api/types'
import CompanyOptionsFields from '../components/CompanyOptionsFields.vue'
import OfficeRoomPanel from '../components/OfficeRoomPanel.vue'
import { epicRecap, insignia, totalXp } from '../lib/company'

/** Screen 3 of crawl-spec §3 bis: the Vanguard's office, the heart of the Crawl tab. */
const props = defineProps<{ id: string }>()
const { t, d } = useI18n()
const router = useRouter()
const confirm = useConfirm()
const { language } = storeToRefs(usePreferences())
const view = useCompany(() => props.id)
const company = computed(() => view.data.value?.company)
const items = useItems()
const adventurers = useAdventurers()
/** The adventurers still to unlock in the story: shown only when the GM asks (a spoiler). */
const unlocking = ref(false)
const hiddenAdventurers = computed(() => (adventurers.data.value ?? []).filter((a) => a.hidden))
const unlocked = computed(() => company.value?.unlockedAdventurers ?? [])
const unlockedNames = computed(() =>
  unlocked.value
    .map((id) => {
      const card = adventurers.data.value?.find((a) => a.id === id)
      return card ? pick(card.name, language.value) : (id.split('/').pop() ?? id)
    })
    .join(', '),
)
function toggleUnlock(id: string, on: boolean) {
  const next = on ? [...new Set([...unlocked.value, id])] : unlocked.value.filter((a) => a !== id)
  update.mutate({ unlockedAdventurers: next })
}
const office = useOfficeRoom(() => props.id)
const votesFor = (scenario: string) => office.data.value?.tally.find((v) => v.scenario === scenario)?.votes ?? 0
const boardTitles = computed(() =>
  Object.fromEntries((view.data.value?.board ?? []).map((c) => [c.scenario, pick(c.title, language.value)])),
)
const recap = computed(() =>
  company.value?.status === 'finished' && company.value.rule === 'epic' ? epicRecap(company.value) : null,
)
const update = useUpdateCompany(() => props.id)
const redraw = useRedrawContracts(() => props.id)
const launch = useLaunchContract(() => props.id)
const remove = useDeleteCompany()
const error = computed(
  () => update.error.value ?? redraw.error.value ?? launch.error.value ?? remove.error.value ?? null,
)

const renaming = ref<string | null>(null)
const rankOptions = computed(() =>
  (view.data.value?.ranks ?? []).map((value) => ({ value, label: t('crawl.rank', { rank: value }) })),
)
const nextRank = computed(() => {
  const c = company.value
  if (!c || c.rule === 'free') return null
  return c.rank
})
const active = computed(() => company.value?.status === 'active')

function itemName(id: string | null | undefined): string {
  if (!id) return '?'
  const card = items.data.value?.find((i) => i.id === id)
  return card ? pick(card.name, language.value) : (id.split('/').pop() ?? id)
}

function play(scenario: string) {
  launch.mutate(scenario, { onSuccess: ({ game }) => void router.push({ name: 'play', params: { id: game.id } }) })
}

/** A generated contract asked by its seed (C5), at the board's Rank: the same seed, the same contract. */
const seed = ref<number | null>(null)
function playSeed() {
  const rank = view.data.value?.boardRank
  if (seed.value == null || !rank) return
  play(`generated:scenario/crawl-${rank}-${Math.trunc(seed.value)}`)
}

function rename() {
  const name = renaming.value?.trim()
  if (name) update.mutate({ name }, { onSuccess: () => (renaming.value = null) })
}

function archive(archived: boolean) {
  update.mutate({ archived })
}

function destroy() {
  confirm.require({
    message: t('crawl.office.deleteConfirm'),
    acceptProps: { label: t('common.delete'), severity: 'danger' },
    rejectProps: { label: t('common.cancel'), severity: 'secondary', text: true },
    accept: () => remove.mutate(props.id, { onSuccess: () => void router.push({ name: 'crawl' }) }),
  })
}

/** The palier C options (crawl-spec C2, C3, C6): changed for the next contracts. */
const options = computed<CompanyOptions>({
  get: () => ({ deadline: false, returnEarly: false, affixes: false, generated: false, ...view.data.value?.company.options }),
  set: (value) => update.mutate({ options: value }),
})

/** What became of the conclusion's bonus, in words. */
function bonusLine(entry: ChronicleEntry): string {
  if (!entry.bonus) return ''
  return t(`crawl.bonus.${entry.bonus}`, { gold: entry.bonusGold ?? 0, rounds: entry.rounds ?? 0, limit: entry.roundLimit ?? 0 })
}

function outcomeSeverity(entry: ChronicleEntry): 'success' | 'danger' | 'secondary' {
  return entry.outcome === 'success' ? 'success' : entry.outcome === 'gameOver' ? 'danger' : 'secondary'
}
</script>

<template>
  <main class="office">
    <ProgressSpinner v-if="view.isPending.value" :aria-label="t('common.loading')" />
    <Message v-else-if="view.isError.value" severity="error">
      {{ t('common.error', { message: view.error.value?.message ?? '' }) }}
    </Message>
    <template v-else-if="company && view.data.value">
      <header class="head">
        <div class="badge" :aria-label="t('crawl.rank', { rank: company.rank })">
          <span class="insignia">{{ insignia(company.rank) }}</span>
          <strong>{{ t('crawl.rank', { rank: company.rank }) }}</strong>
        </div>
        <div class="title">
          <h1 v-if="renaming === null">
            {{ company.name }}
            <Button
              v-if="active"
              icon="pi pi-pencil"
              text
              size="small"
              :aria-label="t('crawl.office.rename')"
              @click="renaming = company.name"
            />
          </h1>
          <form v-else class="rename" @submit.prevent="rename">
            <InputText v-model="renaming" maxlength="60" :aria-label="t('crawl.new.name')" />
            <Button type="submit" icon="pi pi-check" :aria-label="t('crawl.office.save')" />
            <Button icon="pi pi-times" text :aria-label="t('common.cancel')" @click="renaming = null" />
          </form>
          <p class="hint">
            {{ t(`crawl.rules.${company.rule}`) }} · {{ t('crawl.gold', { gold: company.party?.gold ?? 0 }) }} ·
            {{ t('crawl.office.xp', { xp: totalXp(company.party?.party) }) }}
            <Tag v-if="company.status !== 'active'" :value="t(`crawl.status.${company.status}`)" severity="secondary" />
          </p>
          <p v-if="nextRank" class="hint">{{ t('crawl.office.nextRank', { rank: nextRank }) }}</p>
        </div>
        <div class="actions">
          <Button
            as="a"
            :href="companiesApi.exportUrl(company.id)"
            download
            icon="pi pi-download"
            :label="t('crawl.office.export')"
            severity="secondary"
            size="small"
            class="link"
          />
          <Button
            v-if="company.status !== 'finished'"
            :icon="company.status === 'archived' ? 'pi pi-inbox' : 'pi pi-box'"
            :label="company.status === 'archived' ? t('crawl.office.unarchive') : t('crawl.office.archive')"
            severity="secondary"
            size="small"
            @click="archive(company.status !== 'archived')"
          />
          <Button
            icon="pi pi-trash"
            severity="danger"
            text
            size="small"
            :aria-label="t('common.delete')"
            @click="destroy"
          />
        </div>
      </header>

      <Message v-if="error" severity="error">{{ error.message }}</Message>
      <Message v-if="view.data.value.currentGameFinished" severity="success">{{ t('crawl.office.back') }}</Message>

      <section v-if="recap" class="recap" :aria-labelledby="'recap-title'">
        <h2 id="recap-title">{{ t('crawl.recap.title') }}</h2>
        <p>
          {{
            recap.won
              ? t('crawl.recap.won', { rank: recap.highestRank })
              : t('crawl.recap.lost', { rank: recap.lastRank })
          }}
        </p>
        <dl>
          <dt>{{ t('crawl.recap.ranks') }}</dt>
          <dd>
            {{ recap.ranksWon.length ? recap.ranksWon.map((r) => t('crawl.rank', { rank: r })).join(', ') : '—' }}
          </dd>
          <dt>{{ t('crawl.recap.contracts') }}</dt>
          <dd>{{ t('crawl.record', { won: recap.successes, lost: recap.failures }) }}</dd>
          <dt>{{ t('crawl.recap.gains') }}</dt>
          <dd>{{ t('crawl.office.gains', { gold: recap.gold, xp: recap.xp }) }}</dd>
          <dt>{{ t('crawl.recap.adventurers') }}</dt>
          <dd>{{ recap.adventurers.map((a) => `${a.name} (${a.xp} XP)`).join(', ') || '—' }}</dd>
        </dl>
      </section>

      <section :aria-labelledby="'party-title'">
        <h2 id="party-title">{{ t('crawl.office.party') }}</h2>
        <p v-if="!company.party?.party.length" class="hint">{{ t('crawl.office.noParty') }}</p>
        <ul v-else class="party">
          <li v-for="member in company.party.party" :key="member.name">
            <strong>{{ member.name }}</strong>
            <span class="hint">{{ t('crawl.office.memberXp', { xp: member.xp }) }}</span>
            <span>
              {{
                [...(member.equipped ?? []), ...(member.pack ?? [])].map((o) => itemName(o.item)).join(', ') ||
                t('crawl.office.noItem')
              }}
            </span>
          </li>
        </ul>
        <p class="hint">
          {{ unlocked.length ? t('crawl.office.unlocked', { names: unlockedNames }) : t('crawl.office.noUnlocked') }}
        </p>
        <Button
          :label="t('crawl.office.unlockByHand')"
          icon="pi pi-lock-open"
          size="small"
          text
          :aria-expanded="unlocking"
          @click="unlocking = !unlocking"
        />
        <div v-if="unlocking" class="unlock">
          <p class="hint">{{ t('crawl.office.unlockHint') }}</p>
          <label v-for="card in hiddenAdventurers" :key="card.id" class="unlock-choice">
            <Checkbox
              :model-value="unlocked.includes(card.id)"
              binary
              :disabled="update.isPending.value"
              @update:model-value="(on: boolean) => toggleUnlock(card.id, on)"
            />
            {{ pick(card.name, language) }}
          </label>
        </div>
      </section>

      <section :aria-labelledby="'board-title'">
        <div class="board-head">
          <h2 id="board-title">{{ t('crawl.office.board') }}</h2>
          <Select
            v-if="company.rule === 'free' && active && !company.currentGame"
            :model-value="company.rank"
            :options="rankOptions"
            option-label="label"
            option-value="value"
            :aria-label="t('crawl.office.chooseRank')"
            @update:model-value="(rank: number) => update.mutate({ rank })"
          />
          <Button
            icon="pi pi-refresh"
            :label="t('crawl.office.redraw')"
            severity="secondary"
            size="small"
            :disabled="!view.data.value.canRedraw"
            :title="view.data.value.canRedraw ? '' : t('crawl.office.redrawUsed')"
            :loading="redraw.isPending.value"
            @click="redraw.mutate()"
          />
        </div>
        <Message v-if="company.currentGame" severity="info">
          {{ t('crawl.office.inProgress') }}
          <Button
            :label="t('crawl.office.resumeContract')"
            size="small"
            icon="pi pi-play"
            class="inline"
            @click="router.push({ name: 'play', params: { id: company.currentGame } })"
          />
        </Message>
        <p v-else-if="!active" class="hint">{{ t(`crawl.office.closed.${company.status}`) }}</p>
        <p v-if="!view.data.value.board.length" class="hint">
          {{ t('crawl.office.noContract', { rank: view.data.value.boardRank }) }}
        </p>
        <div class="cards">
          <Card v-for="contract in view.data.value.board" :key="contract.scenario">
            <template #title>{{ pick(contract.title, language) }}</template>
            <template #subtitle>
              {{ t('crawl.rank', { rank: contract.rank }) }}
              <span v-if="contract.lootLevel">· {{ t(`crawl.loot.${contract.lootLevel}`, contract.lootLevel) }}</span>
              <Tag v-if="contract.done" :value="t('crawl.office.done')" severity="success" />
              <Tag
                v-if="contract.affix"
                :value="t(`crawl.affix.${contract.affix}`)"
                :title="t(`crawl.affixHint.${contract.affix}`)"
                severity="warn"
              />
              <Tag
                v-if="office.data.value?.status === 'open'"
                :value="t('crawl.room.votes', { n: votesFor(contract.scenario) })"
                severity="info"
              />
            </template>
            <template #content>
              <p class="hint">
                {{ t('crawl.office.encounters', { n: contract.encounters }) }} ·
                {{ t('crawl.office.minutes', { n: contract.minutes }) }} · {{ contract.packs.join(', ') }}
              </p>
              <p v-if="contract.code != null" class="hint">{{ t('crawl.generatedCard', { code: contract.code }) }}</p>
              <p v-if="contract.roundLimit" class="hint">{{ t('crawl.roundLimit', { n: contract.roundLimit }) }}</p>
              <p v-if="contract.affix" class="hint">{{ t(`crawl.affixHint.${contract.affix}`) }}</p>
            </template>
            <template #footer>
              <Button
                icon="pi pi-play"
                :label="t('crawl.office.launch')"
                :aria-label="t('crawl.office.launchContract', { title: pick(contract.title, language) })"
                :disabled="!active || !!company.currentGame"
                :loading="launch.isPending.value && launch.variables.value === contract.scenario"
                @click="play(contract.scenario)"
              />
            </template>
          </Card>
        </div>
        <form v-if="active && company.options?.generated && !company.currentGame" class="seed" @submit.prevent="playSeed">
          <label for="contract-seed">{{ t('crawl.seed.label') }}</label>
          <InputNumber v-model="seed" input-id="contract-seed" :use-grouping="false" :min="0" :max="999999" size="small" />
          <Button type="submit" icon="pi pi-play" size="small" :label="t('crawl.seed.play')" :disabled="seed == null" />
        </form>
        <OfficeRoomPanel v-if="active" :id="id" :room="office.data.value" :titles="boardTitles" class="room" />
      </section>

      <section v-if="active">
        <CompanyOptionsFields v-model="options" :disabled="update.isPending.value" />
      </section>

      <section :aria-labelledby="'chronicle-title'">
        <h2 id="chronicle-title">{{ t('crawl.office.chronicle') }}</h2>
        <p v-if="!company.chronicle.length" class="hint">{{ t('crawl.office.noChronicle') }}</p>
        <ol v-else class="chronicle" reversed>
          <li v-for="entry in [...company.chronicle].reverse()" :key="entry.game">
            <div class="line">
              <Tag :value="t(`crawl.outcome.${entry.outcome}`)" :severity="outcomeSeverity(entry)" />
              <strong>{{ pick(entry.title, language) || entry.scenario }}</strong>
              <span class="hint"
                >{{ t('crawl.rank', { rank: entry.rank }) }} · {{ d(new Date(entry.at), 'short') }}</span
              >
            </div>
            <p v-if="entry.encounters.length" class="hint">
              {{ t('crawl.office.played', { list: entry.encounters.map((e) => pick(e, language)).join(' → ') }) }}
            </p>
            <p v-if="entry.outcome !== 'gameOver'" class="hint">
              {{ t('crawl.office.gains', { gold: entry.goldGained, xp: entry.xpGained }) }}
              <template v-if="entry.itemsGained.length">
                · {{ entry.itemsGained.map((i) => itemName(i)).join(', ') }}
              </template>
            </p>
            <p v-else class="hint">{{ t('crawl.office.lost') }}</p>
            <p v-if="entry.affix" class="hint">{{ t(`crawl.affix.${entry.affix}`) }}</p>
            <p v-if="entry.bonus && entry.bonus !== 'kept'" class="hint">{{ bonusLine(entry) }}</p>
            <p v-if="entry.outcome === 'abandoned'" class="hint">{{ t('crawl.abandonedHint') }}</p>
            <p v-if="entry.fallen.length" class="hint">
              {{ t('crawl.office.fallen', { list: entry.fallen.join(', ') }) }}
            </p>
          </li>
        </ol>
      </section>
    </template>
  </main>
</template>

<style scoped>
.office {
  padding: 1rem;
  display: grid;
  gap: 1.25rem;
  max-width: 1100px;
  margin: 0 auto;
}
.head {
  display: flex;
  flex-wrap: wrap;
  gap: 1rem;
  align-items: center;
}
.badge {
  display: grid;
  place-items: center;
  min-width: 5.5rem;
  padding: 0.5rem 0.75rem;
  border: 2px solid var(--p-primary-color);
  border-radius: 0.5rem 0.5rem 50% 50%;
  background: var(--p-content-background);
}
.insignia {
  color: var(--p-primary-color);
  letter-spacing: -0.1em;
  font-size: 1.2rem;
}
.title {
  flex: 1;
}
.title h1 {
  margin: 0;
}
.rename {
  display: flex;
  gap: 0.25rem;
}
.actions {
  display: flex;
  gap: 0.5rem;
  align-items: center;
}
.link {
  text-decoration: none;
}
.hint {
  margin: 0.15rem 0 0;
  color: var(--p-text-muted-color);
}
h2 {
  margin: 0 0 0.5rem;
}
.party {
  list-style: none;
  padding: 0;
  margin: 0;
  display: grid;
  gap: 0.35rem;
}
.party li {
  display: flex;
  flex-wrap: wrap;
  gap: 0.75rem;
  align-items: baseline;
}
.seed {
  display: flex;
  gap: 0.5rem;
  align-items: center;
  margin: 0.5rem 0;
}
.board-head {
  display: flex;
  flex-wrap: wrap;
  gap: 0.75rem;
  align-items: center;
}
.board-head h2 {
  margin: 0;
  flex: 1;
}
.cards {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr));
  gap: 1rem;
  margin-top: 0.5rem;
}
.room {
  margin-top: 0.75rem;
}
.recap {
  padding: 0.75rem 1rem;
  border: 2px solid var(--p-primary-color);
  border-radius: 0.5rem;
}
.recap dl {
  display: grid;
  grid-template-columns: max-content 1fr;
  gap: 0.25rem 1rem;
  margin: 0.5rem 0 0;
}
.recap dt {
  font-weight: 600;
}
.recap dd {
  margin: 0;
}
.inline {
  margin-left: 0.5rem;
}
.chronicle {
  margin: 0;
  padding-left: 1.5rem;
  display: grid;
  gap: 0.6rem;
}
.line {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  align-items: center;
}
.chronicle p {
  margin: 0.1rem 0 0;
}
.unlock {
  display: flex;
  flex-direction: column;
  gap: 0.4rem;
}
.unlock-choice {
  display: flex;
  align-items: center;
  gap: 0.5rem;
}
</style>
