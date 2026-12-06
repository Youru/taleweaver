<script setup lang="ts">
import { ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import { assetUrl } from '@/shared/api/assets'

/** A combatant's card, opened large: to read with one's own eyes what the app says of it. */
const props = defineProps<{ image?: string | null; name: string }>()
const { t } = useI18n()
const open = ref(false)
</script>

<template>
  <span v-if="props.image && assetUrl(props.image)" class="card-button">
    <Button
      :label="t('card.show')"
      icon="pi pi-id-card"
      size="small"
      text
      :aria-label="t('card.of', { name })"
      @click="open = true"
    />
    <Dialog v-model:visible="open" modal dismissable-mask :header="name" class="card-dialog">
      <img :src="assetUrl(props.image)" :alt="t('card.of', { name })" draggable="false" />
    </Dialog>
  </span>
</template>

<style>
.card-button {
  display: inline-flex;
}
.card-dialog {
  max-width: min(92vw, 44rem);
}
.card-dialog img {
  display: block;
  max-width: 100%;
  max-height: 78vh;
  margin: 0 auto;
  object-fit: contain;
}
</style>
