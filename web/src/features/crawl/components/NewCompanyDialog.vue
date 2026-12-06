<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import Message from 'primevue/message'
import Select from 'primevue/select'
import SelectButton from 'primevue/selectbutton'
import { useCreateCompany, useContractRanks } from '../api/queries'
import type { CompanyOptions, CompanyRule, CompanyView } from '../api/types'
import CompanyOptionsFields from './CompanyOptionsFields.vue'
import { randomCompanyName, rules, startRanks } from '../lib/company'

/** Screen 2 of crawl-spec §3 bis: name, progression rule, starting Rank. The adventurers come with the first contract. */
const props = defineProps<{ visible: boolean }>()
const emit = defineEmits<{ close: []; created: [company: CompanyView] }>()
const { t } = useI18n()

const name = ref(randomCompanyName())
const rule = ref<CompanyRule>('ordered')
const rank = ref(1)
const noOptions: CompanyOptions = { deadline: false, returnEarly: false, affixes: false, generated: false }
const options = ref<CompanyOptions>({ ...noOptions })
const ranks = useContractRanks()
const rankOptions = computed(() =>
  startRanks(rule.value, ranks.data.value ?? []).map((value) => ({ value, label: t('crawl.rank', { rank: value }) })),
)
const ruleOptions = computed(() => rules.map((value) => ({ value, label: t(`crawl.rules.${value}`) })))
const create = useCreateCompany()

watch(
  () => props.visible,
  (open) => {
    if (open) {
      name.value = randomCompanyName()
      rule.value = 'ordered'
      rank.value = 1
      options.value = { ...noOptions }
      create.reset()
    }
  },
)
watch(rule, (value) => {
  if (value === 'epic') rank.value = 1
})

function submit() {
  create.mutate(
    { name: name.value.trim(), rule: rule.value, startRank: rank.value, options: options.value },
    { onSuccess: (company) => emit('created', company) },
  )
}
</script>

<template>
  <Dialog
    :visible="visible"
    modal
    :header="t('crawl.new.title')"
    :style="{ width: 'min(32rem, 95vw)' }"
    @update:visible="(v: boolean) => !v && emit('close')"
  >
    <form class="form" @submit.prevent="submit">
      <label for="company-name">{{ t('crawl.new.name') }}</label>
      <div class="row">
        <InputText id="company-name" v-model="name" maxlength="60" class="grow" />
        <Button
          icon="pi pi-sync"
          severity="secondary"
          text
          :aria-label="t('crawl.new.another')"
          :title="t('crawl.new.another')"
          @click="name = randomCompanyName()"
        />
      </div>

      <span id="company-rule">{{ t('crawl.new.rule') }}</span>
      <SelectButton
        v-model="rule"
        :options="ruleOptions"
        option-label="label"
        option-value="value"
        :allow-empty="false"
        aria-labelledby="company-rule"
      />
      <p class="hint">{{ t(`crawl.rulesHint.${rule}`) }}</p>

      <label for="company-rank">{{ t('crawl.new.startRank') }}</label>
      <Select
        v-model="rank"
        input-id="company-rank"
        :options="rankOptions"
        option-label="label"
        option-value="value"
        :disabled="rule === 'epic'"
      />
      <p class="hint">{{ t('crawl.new.adventurers') }}</p>

      <CompanyOptionsFields v-model="options" />

      <Message v-if="create.error.value" severity="error">{{ create.error.value.message }}</Message>
      <div class="buttons">
        <Button :label="t('common.cancel')" severity="secondary" text @click="emit('close')" />
        <Button
          type="submit"
          icon="pi pi-flag"
          :label="t('crawl.new.create')"
          :disabled="!name.trim()"
          :loading="create.isPending.value"
        />
      </div>
    </form>
  </Dialog>
</template>

<style scoped>
.form {
  display: grid;
  gap: 0.5rem;
}
.row {
  display: flex;
  gap: 0.25rem;
}
.grow {
  flex: 1;
}
.hint {
  margin: 0;
  color: var(--p-text-muted-color);
  font-size: 0.9rem;
}
.buttons {
  display: flex;
  justify-content: flex-end;
  gap: 0.5rem;
  margin-top: 0.5rem;
}
</style>
