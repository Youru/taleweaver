<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import Message from 'primevue/message'
import ProgressSpinner from 'primevue/progressspinner'
import { useGallery } from '../api/gallery'
import GalleryBrowser from '../components/GalleryBrowser.vue'

/** Every picture of the game, out of any game (/gallery). */
const { t } = useI18n()
const gallery = useGallery()
</script>

<template>
  <main class="page">
    <h1>{{ t('gallery.title') }}</h1>
    <Message v-if="gallery.error.value" severity="error">
      {{ t('common.error', { message: gallery.error.value.message }) }}
    </Message>
    <GalleryBrowser v-else-if="gallery.data.value" :pictures="gallery.data.value" />
    <ProgressSpinner v-else :aria-label="t('common.loading')" />
  </main>
</template>

<style scoped>
.page {
  max-width: 100rem;
  margin: 0 auto;
  padding: 0 1rem 1rem;
}
h1 {
  margin: 0 0 0.5rem;
  font-size: 1.5rem;
}
</style>
