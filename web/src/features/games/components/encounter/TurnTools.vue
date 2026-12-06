<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Menu from 'primevue/menu'
import Select from 'primevue/select'
import type { AdventurerState, EncounterCommand, EncounterState } from '../../api/types'
import { figureName, figuresInPlay, reactionKinds } from '../../lib/play'

/**
 * Beside the turn: the reaction that interrupts the turn (it
 * resumes when it ends), and the AI step none of whose instructions is possible.
 */
const props = defineProps<{
  encounter: EncounterState
  party: AdventurerState[]
  locked: boolean
  /** An AI question waits: no reaction then, the "More" menu steps aside. */
  asking?: boolean
}>()
const emit = defineEmits<{
  command: [command: EncounterCommand]
  duel: [figure: string, target?: string]
}>()

const { t } = useI18n()

const reaction = computed(() => props.encounter.reactions?.at(-1))

const opened = ref(false)
// A reaction belongs to the turn it interrupts: the form closes when the turn moves on
watch(
  () => [props.encounter.round, props.encounter.currentTurn, props.encounter.activation?.figures[0]],
  () => (opened.value = false),
)
const menu = ref<InstanceType<typeof Menu> | null>(null)
const moreItems = computed(() => [
  { label: t('turnTools.reaction'), icon: 'pi pi-reply', command: () => (opened.value = !opened.value) },
  ...(props.encounter.lastStep && !reaction.value
    ? [
        {
          label: t('turnTools.noInstruction'),
          icon: 'pi pi-ban',
          title: t('turnTools.noInstructionHint'),
          command: () => emit('command', { type: 'noInstruction' }),
        },
      ]
    : []),
])
const figures = computed(() => figuresInPlay(props.encounter).map((value) => ({ value, label: figureName(value) })))
const kinds = computed(() => reactionKinds.map((value) => ({ value, label: t(`turnTools.kind.${value}`) })))
const kind = ref<(typeof reactionKinds)[number]>('counter')
const who = ref<string>()
const against = ref<string>()

function react() {
  if (!who.value) return
  emit('command', { type: 'react', figure: who.value, kind: kind.value, against: against.value })
  opened.value = false
}
/** A Redirect is the attacker's Attack on the new target; the others are the reactor's own. */
function resolve() {
  const r = reaction.value
  if (!r) return
  if (r.kind === 'redirect' && r.against) emit('duel', r.against, r.figure)
  else emit('duel', r.figure, r.against ?? undefined)
}
</script>

<template>
  <section class="tools" :aria-label="t('turnTools.title')">
    <div v-if="reaction" class="reaction" role="status">
      <strong>
        {{ t(`turnTools.kind.${reaction.kind}`) }} : {{ figureName(reaction.figure) }}
        <template v-if="reaction.against"> → {{ figureName(reaction.against) }}</template>
      </strong>
      <span>{{ t('turnTools.interrupted') }}</span>
      <Button :label="t('turnTools.resolve')" icon="pi pi-bolt" size="small" :disabled="locked" @click="resolve" />
      <Button
        :label="t('turnTools.resume')"
        icon="pi pi-play"
        size="small"
        severity="secondary"
        :disabled="locked"
        @click="emit('command', { type: 'endReaction' })"
      />
    </div>

    <!-- Seldom needed: kept behind one button -->
    <div v-if="!asking || opened" class="row">
      <Button
        icon="pi pi-ellipsis-h"
        :label="t('turnTools.more')"
        size="small"
        text
        severity="secondary"
        aria-haspopup="true"
        :disabled="locked"
        @click="menu?.toggle($event)"
      />
      <Menu ref="menu" :model="moreItems" popup />
    </div>
    <form v-if="opened" class="row" @submit.prevent="react" @keydown.esc.stop="opened = false">
      <Select
        v-model="kind"
        :options="kinds"
        option-label="label"
        option-value="value"
        size="small"
        :aria-label="t('turnTools.reaction')"
      />
      <Select
        v-model="who"
        :options="figures"
        option-label="label"
        option-value="value"
        size="small"
        :placeholder="t(kind === 'redirect' ? 'turnTools.newTarget' : 'turnTools.who')"
        :aria-label="t(kind === 'redirect' ? 'turnTools.newTarget' : 'turnTools.who')"
      />
      <Select
        v-model="against"
        :options="figures"
        option-label="label"
        option-value="value"
        size="small"
        :placeholder="t(kind === 'redirect' ? 'turnTools.attacker' : 'turnTools.against')"
        :aria-label="t(kind === 'redirect' ? 'turnTools.attacker' : 'turnTools.against')"
      />
      <Button type="submit" :label="t('turnTools.start')" size="small" :disabled="locked || !who" />
      <Button :label="t('common.cancel')" size="small" text severity="secondary" @click="opened = false" />
    </form>
  </section>
</template>

<style scoped>
.tools {
  flex: none;
  display: flex;
  flex-direction: column;
  gap: 0.35rem;
  max-height: 14rem;
  overflow-y: auto;
}
.row,
.reaction {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.3rem;
}
.row :deep(.p-button-sm) {
  padding: 0.15rem 0.4rem;
}
.reaction {
  padding: 0.4rem 0.6rem;
  border-left: 3px solid var(--p-orange-400);
}
.label {
  font-size: 0.85rem;
  color: var(--p-text-muted-color);
}
</style>
