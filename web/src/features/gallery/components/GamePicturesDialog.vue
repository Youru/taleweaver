<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import Message from 'primevue/message'
import ProgressSpinner from 'primevue/progressspinner'
import SelectButton from 'primevue/selectbutton'
import { assetUrl } from '@/shared/api/assets'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { isHostDevice } from '@/shared/lib/screen'
import { maxDisplayed, useShowToPlayers } from '@/shared/lib/showToPlayers'
import { useGallery, useGamePictures } from '../api/gallery'
import { useDisplay } from '../lib/display'
import GalleryBrowser from './GalleryBrowser.vue'

/** The pictures of the game being played, and what the GM leaves of them on the players' screens. */
const props = defineProps<{ gameId: string; version: string | number }>()
const open = defineModel<boolean>('open', { required: true })
const emit = defineEmits<{ room: [] }>()
const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
// The whole gallery stays on the GM's computer, as the workshop does
const host = isHostDevice()

const source = ref<'game' | 'all'>('game')
const sources = computed(() =>
  (['game', 'all'] as const).map((value) => ({ value, label: t(`gallery.source.${value}`) })),
)
const inGame = useGamePictures(
  () => props.gameId,
  () => props.version,
  open,
)
const whole = useGallery(() => open.value && source.value === 'all')
const pictures = computed(() => (source.value === 'all' ? whole.data.value : inGame.data.value))
const failure = computed(() => (source.value === 'all' ? whole.error.value : inGame.error.value))

const sharing = useShowToPlayers()
const display = useDisplay()
/** The cards of the enemies in sight: what a table wants to read during a fight. */
const enemies = computed(() => (inGame.data.value ?? []).filter((p) => p.category === 'enemies' && !p.hidden))
const showEnemies = () =>
  void display.set(
    enemies.value
      .slice(0, maxDisplayed)
      .map((p) => ({ image: p.image, caption: pick(p.name, language.value), rotation: p.rotation })),
  )
function toRoom() {
  open.value = false
  emit('room')
}
</script>

<template>
  <Dialog
    v-model:visible="open"
    modal
    :header="t('gallery.gameTitle')"
    :style="{ width: 'min(96vw, 80rem)', height: '92dvh' }"
  >
    <Message v-if="!sharing" severity="info" :closable="false">
      {{ t('gallery.needsRoom') }}
      <Button :label="t('room.gm.button')" icon="pi pi-mobile" text size="small" @click="toRoom" />
    </Message>
    <section v-else class="on-show">
      <header>
        <h3>{{ t('gallery.onShow') }}</h3>
        <Button
          v-if="enemies.length"
          :label="t('gallery.showEnemies', { n: enemies.length })"
          icon="pi pi-desktop"
          size="small"
          @click="showEnemies"
        />
        <Button
          v-if="display.pictures.value.length"
          :label="t('gallery.clear')"
          icon="pi pi-times"
          size="small"
          severity="secondary"
          @click="display.set([])"
        />
      </header>
      <p v-if="display.error.value" class="error" role="alert">{{ display.error.value }}</p>
      <ul v-if="display.pictures.value.length">
        <li v-for="picture in display.pictures.value" :key="picture.image">
          <button
            type="button"
            :aria-label="`${t('gallery.unpin')} : ${picture.caption ?? ''}`"
            :title="t('gallery.unpin')"
            @click="display.toggle(picture)"
          >
            <img
              :src="assetUrl(picture.image, 160)"
              alt=""
              :style="picture.rotation ? { transform: `rotate(${picture.rotation}deg)` } : undefined"
            />
            <i class="pi pi-times" aria-hidden="true" />
          </button>
        </li>
      </ul>
      <p v-else>{{ t('gallery.nothingOnShow') }}</p>
    </section>
    <SelectButton
      v-if="host"
      v-model="source"
      class="source"
      :options="sources"
      option-label="label"
      option-value="value"
      :allow-empty="false"
      :aria-label="t('gallery.title')"
    />
    <Message v-if="failure" severity="error">{{ t('common.error', { message: failure.message }) }}</Message>
    <GalleryBrowser v-else-if="pictures" :key="source" :pictures="pictures" :in-game="source === 'game'" />
    <ProgressSpinner v-else :aria-label="t('common.loading')" />
  </Dialog>
</template>

<style scoped>
.on-show {
  margin-bottom: 0.75rem;
}
.on-show header {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem;
}
.on-show h3 {
  flex: 1;
  margin: 0;
}
.on-show p {
  margin: 0.25rem 0;
  opacity: 0.8;
}
.on-show .error {
  color: var(--p-red-600);
}
.on-show ul {
  display: flex;
  flex-wrap: wrap;
  gap: 0.4rem;
  margin: 0.5rem 0 0;
  padding: 0;
  list-style: none;
}
.on-show li button {
  position: relative;
  width: 5rem;
  height: 5rem;
  padding: 0;
  border: 1px solid var(--p-content-border-color);
  border-radius: 0.4rem;
  background: none;
  overflow: hidden;
  cursor: pointer;
}
.on-show img {
  width: 100%;
  height: 100%;
  object-fit: contain;
}
.on-show li i {
  position: absolute;
  top: 0.15rem;
  right: 0.15rem;
  padding: 0.2rem;
  border-radius: 50%;
  background: rgb(0 0 0 / 0.65);
  color: #fff;
  font-size: 0.7rem;
}
.source {
  margin-bottom: 0.75rem;
}
</style>
