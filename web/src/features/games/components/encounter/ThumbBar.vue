<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import type { Prompt } from '../../api/types'
import { isYesNo } from '../../lib/prompts'

/**
 * On a touch screen, what the GM does all evening stays under the thumb, at the bottom of the column: undo, yes and no,
 * the next turn. The computer has its keyboard instead (lib/shortcuts).
 */
const props = defineProps<{
  prompt: Prompt | undefined
  /** The answer the board suggests. */
  suggested?: 'yes' | 'no'
  started: boolean
  canUndo: boolean
  /** No next turn: a question is pending, a command is running. */
  blocked: boolean
  pending: boolean
}>()
const emit = defineEmits<{ undo: []; answer: [option: string]; next: [] }>()
const { t } = useI18n()
const yesNo = computed(() => isYesNo(props.prompt))
</script>

<template>
  <div class="thumb" role="group" :aria-label="t('play.thumbBar')">
    <Button
      icon="pi pi-undo"
      severity="secondary"
      :aria-label="t('play.undo')"
      :disabled="!canUndo"
      @click="emit('undo')"
    />
    <template v-if="yesNo">
      <Button
        v-for="option in ['yes', 'no']"
        :key="option"
        class="main"
        :label="t(`prompt.${option}`)"
        :outlined="!!suggested && suggested !== option"
        :severity="(suggested ?? 'yes') === option ? undefined : 'secondary'"
        :disabled="pending"
        @click="emit('answer', option)"
      />
    </template>
    <Button
      v-else
      class="main"
      :label="started ? t('play.nextTurn') : t('play.startRound')"
      icon="pi pi-step-forward"
      :disabled="blocked"
      @click="emit('next')"
    />
  </div>
</template>

<style scoped>
.thumb {
  display: flex;
  flex: none;
  gap: 0.5rem;
}
.thumb :deep(.p-button) {
  min-width: 3.5rem;
  min-height: 3.5rem;
  font-size: 1.1rem;
}
.main {
  flex: 1;
}
</style>
