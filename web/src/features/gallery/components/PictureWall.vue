<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, useTemplateRef } from 'vue'
import { assetUrl } from '@/shared/api/assets'
import type { DisplayedPicture } from '@/shared/lib/showToPlayers'
import { wallColumns } from '../lib/wall'

/** The pictures left on show, each as large as the screen allows; a touch gives one to enlarge. */
const props = defineProps<{ pictures: DisplayedPicture[] }>()
const emit = defineEmits<{ select: [picture: DisplayedPicture] }>()

const wall = useTemplateRef<HTMLElement>('wall')
const screen = ref(16 / 9)
const ratios = ref<Record<string, number>>({})
const observer = new ResizeObserver(([entry]) => {
  const { width = 0, height = 0 } = entry?.contentRect ?? {}
  if (width && height) screen.value = width / height
})
onMounted(() => wall.value && observer.observe(wall.value))
onBeforeUnmount(() => observer.disconnect())

const sideways = (picture: DisplayedPicture) => picture.rotation % 180 !== 0
function loaded(picture: DisplayedPicture, event: Event) {
  const { naturalWidth: w, naturalHeight: h } = event.target as HTMLImageElement
  if (w && h) ratios.value[picture.image] = sideways(picture) ? h / w : w / h
}
const columns = computed(() => {
  const known = props.pictures.map((p) => ratios.value[p.image] ?? 1.2)
  const mean = known.reduce((sum, ratio) => sum + ratio, 0) / (known.length || 1)
  return wallColumns(props.pictures.length, screen.value, mean)
})
const rows = computed(() => Math.ceil(props.pictures.length / columns.value))
</script>

<template>
  <ul
    ref="wall"
    class="wall"
    :style="{ gridTemplateColumns: `repeat(${columns}, 1fr)`, gridTemplateRows: `repeat(${rows}, 1fr)` }"
  >
    <li v-for="picture in pictures" :key="picture.image">
      <button type="button" :aria-label="picture.caption ?? undefined" @click="emit('select', picture)">
        <!-- The original: read from the other end of the table -->
        <img
          :src="assetUrl(picture.image)"
          :alt="picture.caption ?? ''"
          :class="{ sideways: sideways(picture) }"
          :style="picture.rotation ? { transform: `rotate(${picture.rotation}deg)` } : undefined"
          draggable="false"
          @load="loaded(picture, $event)"
        />
      </button>
    </li>
  </ul>
</template>

<style scoped>
.wall {
  display: grid;
  gap: 0.4rem;
  min-height: 0;
  margin: 0;
  padding: 0;
  list-style: none;
}
li {
  container-type: size;
  min-width: 0;
  min-height: 0;
}
button {
  display: grid;
  place-items: center;
  place-content: center;
  width: 100%;
  height: 100%;
  padding: 0;
  border: 0;
  background: none;
  overflow: hidden;
  cursor: zoom-in;
}
/* As large as its cell, small originals included */
img {
  width: 100cqw;
  height: 100cqh;
  object-fit: contain;
}
img.sideways {
  width: 100cqh;
  height: 100cqw;
}
</style>
