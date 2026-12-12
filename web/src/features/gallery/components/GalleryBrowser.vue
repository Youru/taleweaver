<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import IconField from 'primevue/iconfield'
import InputIcon from 'primevue/inputicon'
import InputText from 'primevue/inputtext'
import Select from 'primevue/select'
import ToggleSwitch from 'primevue/toggleswitch'
import { assetUrl } from '@/shared/api/assets'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { useShowToPlayers } from '@/shared/lib/showToPlayers'
import type { GalleryCategory, GalleryPicture } from '../api/gallery'
import { useDisplay } from '../lib/display'
import { filterGallery } from '../lib/filter'
import PictureDialog from './PictureDialog.vue'

/**
 * Pictures by category, filtered by name and by box. The hidden ones stay away until asked for, at each opening:
 * the choice is never kept.
 */
const props = defineProps<{
  pictures: GalleryPicture[]
  /** In a game, "hidden" is what the players have not seen. */
  inGame?: boolean
}>()
const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const sharing = useShowToPlayers()
const display = useDisplay()

const category = ref<GalleryCategory | null>(null)
const pack = ref<string | null>(null)
const search = ref('')
const hidden = ref(false)
const result = computed(() =>
  filterGallery(props.pictures, {
    category: category.value,
    pack: pack.value,
    search: search.value,
    hidden: hidden.value,
  }),
)
const packs = computed(() =>
  [...new Set(props.pictures.flatMap((p) => p.pack ?? []))].map((id) => ({ value: id, label: id.toUpperCase() })),
)

const page = 120
const limit = ref(page)
const open = ref<number | null>(null)
watch([category, pack, search, hidden], () => {
  limit.value = page
  open.value = null
})
const visible = computed(() => result.value.shown.slice(0, limit.value))

const nameOf = (picture: GalleryPicture) => pick(picture.name, language.value)
const pinLabel = (picture: GalleryPicture) => t(display.has(picture.image) ? 'gallery.unpin' : 'gallery.pin')
const pin = (picture: GalleryPicture) =>
  void display.toggle({ image: picture.image, caption: nameOf(picture), rotation: picture.rotation })
</script>

<template>
  <div class="gallery">
    <div class="filters">
      <IconField class="search">
        <InputIcon class="pi pi-search" />
        <InputText v-model="search" :placeholder="t('gallery.search')" :aria-label="t('gallery.search')" fluid />
      </IconField>
      <Select
        v-if="packs.length > 1"
        v-model="pack"
        :options="packs"
        option-label="label"
        option-value="value"
        :placeholder="t('gallery.allPacks')"
        :aria-label="t('gallery.allPacks')"
        show-clear
      />
      <label class="hidden-toggle">
        <ToggleSwitch v-model="hidden" />
        {{ t(inGame ? 'gallery.showUnseen' : 'gallery.showHidden') }}
      </label>
    </div>
    <div class="categories" role="group" :aria-label="t('gallery.categories')">
      <button type="button" :aria-pressed="category === null" @click="category = null">
        {{ t('gallery.all') }} <small>{{ result.total }}</small>
      </button>
      <button
        v-for="c in result.categories"
        :key="c.category"
        type="button"
        :aria-pressed="category === c.category"
        @click="category = c.category"
      >
        {{ t(`gallery.category.${c.category}`) }} <small>{{ c.count }}</small>
      </button>
    </div>
    <p v-if="display.error.value" class="error" role="alert">{{ display.error.value }}</p>
    <p v-if="result.masked" class="muted">
      <i class="pi pi-eye-slash" aria-hidden="true" />
      {{ t(inGame ? 'gallery.maskedUnseen' : 'gallery.masked', { n: result.masked }) }}
    </p>
    <p v-if="!result.shown.length" class="muted">{{ t('gallery.none') }}</p>
    <ul class="grid">
      <li v-for="(picture, i) in visible" :key="picture.image" :class="{ pinned: display.has(picture.image) }">
        <button type="button" class="picture" :aria-label="nameOf(picture)" @click="open = i">
          <span class="frame">
            <img
              :src="assetUrl(picture.image, 320)"
              alt=""
              loading="lazy"
              draggable="false"
              :style="picture.rotation ? { transform: `rotate(${picture.rotation}deg)` } : undefined"
            />
          </span>
          <span class="name">{{ nameOf(picture) }}</span>
          <small v-if="picture.detail">{{ picture.detail }}</small>
        </button>
        <i v-if="picture.hidden" class="secret pi pi-eye-slash" :title="t('gallery.hidden')" />
        <Button
          v-if="sharing"
          class="pin"
          :icon="display.has(picture.image) ? 'pi pi-check' : 'pi pi-desktop'"
          :severity="display.has(picture.image) ? undefined : 'secondary'"
          rounded
          size="small"
          :disabled="!display.has(picture.image) && display.full.value"
          :aria-label="`${pinLabel(picture)} : ${nameOf(picture)}`"
          :title="pinLabel(picture)"
          @click="pin(picture)"
        />
      </li>
    </ul>
    <Button
      v-if="result.shown.length > limit"
      class="more"
      :label="t('gallery.more', { n: result.shown.length - limit })"
      severity="secondary"
      @click="limit += page"
    />
    <PictureDialog v-model:index="open" :pictures="result.shown" />
  </div>
</template>

<style scoped>
.gallery {
  display: flex;
  flex-direction: column;
  gap: 0.6rem;
}
.filters {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.6rem 1rem;
}
.search {
  flex: 1 1 14rem;
}
.hidden-toggle {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  cursor: pointer;
}
.categories {
  display: flex;
  flex-wrap: wrap;
  gap: 0.35rem;
}
.categories button {
  padding: 0.3rem 0.7rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: 1rem;
  background: var(--p-content-background);
  color: inherit;
  font: inherit;
  cursor: pointer;
}
.categories button[aria-pressed='true'] {
  border-color: var(--mid-crimson);
  background: var(--mid-crimson);
  color: var(--mid-cream);
}
.categories small {
  opacity: 0.75;
}
.muted {
  margin: 0;
  opacity: 0.8;
}
.error {
  margin: 0;
  color: var(--p-red-600);
}
.grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(10rem, 1fr));
  gap: 0.6rem;
  margin: 0;
  padding: 0;
  list-style: none;
}
.grid li {
  position: relative;
  min-width: 0;
}
.picture {
  display: flex;
  flex-direction: column;
  width: 100%;
  height: 100%;
  padding: 0.4rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: 0.5rem;
  background: var(--p-content-background);
  color: inherit;
  font: inherit;
  text-align: center;
  cursor: zoom-in;
}
.pinned .picture {
  outline: 3px solid var(--mid-crimson);
}
/* A square: a card stored on its side is turned without leaving it */
.frame {
  aspect-ratio: 1;
  overflow: hidden;
}
.frame img {
  width: 100%;
  height: 100%;
  object-fit: contain;
}
.name {
  overflow-wrap: anywhere;
  font-weight: 600;
}
.secret {
  position: absolute;
  top: 0.5rem;
  left: 0.5rem;
  padding: 0.3rem;
  border-radius: 50%;
  background: rgb(0 0 0 / 0.65);
  color: #fff;
}
.grid .pin {
  position: absolute;
  top: 0.4rem;
  right: 0.4rem;
}
.more {
  align-self: center;
}
</style>
