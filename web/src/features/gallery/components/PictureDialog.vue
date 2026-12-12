<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import ShowToPlayersButton from '@/shared/components/ShowToPlayersButton.vue'
import { assetUrl } from '@/shared/api/assets'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { useShowToPlayers } from '@/shared/lib/showToPlayers'
import type { GalleryPicture } from '../api/gallery'
import { useDisplay } from '../lib/display'

/** A picture of the gallery, large: its back, the next ones, and what the players see of it. */
const props = defineProps<{ pictures: GalleryPicture[] }>()
const index = defineModel<number | null>('index', { required: true })
const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const sharing = useShowToPlayers()
const display = useDisplay()

const picture = computed(() => (index.value === null ? undefined : props.pictures[index.value]))
const open = computed({
  get: () => !!picture.value,
  set: (value) => {
    if (!value) index.value = null
  },
})
const flipped = ref(false)
const turned = ref(0)
watch(
  () => picture.value?.image,
  () => {
    flipped.value = false
    turned.value = 0
  },
)
const image = computed(() => (flipped.value && picture.value?.back) || picture.value?.image)
const rotation = computed(() => ((picture.value?.rotation ?? 0) + turned.value) % 360)
const name = computed(() => pick(picture.value?.name, language.value))
const pinned = computed(() => !!image.value && display.has(image.value))

function step(by: number) {
  if (index.value === null) return
  index.value = (index.value + by + props.pictures.length) % props.pictures.length
}
function pin() {
  if (image.value) void display.toggle({ image: image.value, caption: name.value, rotation: rotation.value })
}
</script>

<template>
  <Dialog
    v-model:visible="open"
    modal
    dismissable-mask
    :header="[name, picture?.detail].filter(Boolean).join(' · ')"
    :style="{ width: 'min(96vw, 64rem)' }"
    @keydown.left="step(-1)"
    @keydown.right="step(1)"
  >
    <div v-if="picture" class="large">
      <img
        :src="assetUrl(image)"
        :alt="name"
        :class="{ sideways: rotation % 180 !== 0 }"
        :style="{ transform: `rotate(${rotation}deg)` }"
        draggable="false"
      />
    </div>
    <p v-if="display.error.value" class="error" role="alert">{{ display.error.value }}</p>
    <template #footer>
      <div v-if="picture" class="tools">
        <Button icon="pi pi-chevron-left" text rounded :aria-label="t('gallery.previous')" @click="step(-1)" />
        <Button icon="pi pi-chevron-right" text rounded :aria-label="t('gallery.next')" @click="step(1)" />
        <Button v-if="picture.back" :label="t('gallery.flip')" icon="pi pi-sync" text @click="flipped = !flipped" />
        <Button :label="t('gallery.rotate')" icon="pi pi-refresh" text @click="turned += 90" />
        <template v-if="sharing">
          <ShowToPlayersButton :image="image" :caption="name" />
          <Button
            :label="t(pinned ? 'gallery.unpin' : 'gallery.pin')"
            :icon="pinned ? 'pi pi-eye-slash' : 'pi pi-desktop'"
            :severity="pinned ? 'secondary' : undefined"
            :disabled="!pinned && display.full.value"
            @click="pin"
          />
        </template>
      </div>
    </template>
  </Dialog>
</template>

<style scoped>
.large {
  container-type: size;
  display: grid;
  place-items: center;
  place-content: center;
  height: 68dvh;
  overflow: hidden;
}
.large img {
  max-width: 100cqw;
  max-height: 100cqh;
}
.large img.sideways {
  max-width: 100cqh;
  max-height: 100cqw;
}
.tools {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.25rem;
}
.error {
  color: var(--p-red-600);
}
</style>
