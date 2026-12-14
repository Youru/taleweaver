<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import Message from 'primevue/message'
import { useBackups, useRestoreBackup } from '../api/queries'
import { figureLabel } from '@/shared/lib/figureNames'
import { shortId } from '../lib/ids'
import { useErrorText } from '../lib/useErrorText'

/** The copies the app made of a game, and going back to one (what the game was is kept as a copy too). */
const props = defineProps<{ game: string | null }>()
const emit = defineEmits<{ close: []; restored: [id: string] }>()
const { t, d } = useI18n()
const copies = useBackups(() => props.game)
const restore = useRestoreBackup()
const { textOf } = useErrorText()
const error = computed(() => textOf(restore.error.value ?? copies.error.value))

function choose(key: string) {
  const game = props.game
  if (game) restore.mutate({ game, key }, { onSuccess: () => emit('restored', game) })
}
</script>

<template>
  <Dialog
    :visible="!!game"
    modal
    :header="t('home.backups.title')"
    :style="{ width: 'min(36rem, 96vw)' }"
    @update:visible="emit('close')"
  >
    <p>{{ t('home.backups.intro') }}</p>
    <Message v-if="error" severity="error">{{ error }}</Message>
    <p v-if="copies.data.value && !copies.data.value.length">{{ t('home.backups.none') }}</p>
    <ul>
      <li v-for="copy in copies.data.value" :key="copy.key">
        <span>
          <strong>{{ d(new Date(copy.at), 'short') }}</strong>
          <small>
            {{ figureLabel(shortId(copy.currentNode ?? ''))
            }}<template v-if="copy.round"> · {{ t('play.round', { round: copy.round }) }}</template> ·
            {{ t('home.backups.actions', { n: copy.actions }) }}
          </small>
        </span>
        <Button
          :label="t('home.backups.restore')"
          size="small"
          severity="secondary"
          :disabled="restore.isPending.value"
          @click="choose(copy.key)"
        />
      </li>
    </ul>
  </Dialog>
</template>

<style scoped>
p {
  margin: 0 0 0.75rem;
}
ul {
  margin: 0;
  padding: 0;
  list-style: none;
}
li {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  padding: 0.5rem 0;
  border-bottom: 1px solid var(--p-content-border-color);
}
li span {
  display: flex;
  flex-direction: column;
}
small {
  color: var(--p-text-muted-color);
}
</style>
