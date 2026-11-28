<script setup lang="ts">
import { computed } from 'vue'
import { assetUrl } from '@/shared/api/assets'
import { diceText } from '@/shared/lib/diceText'

/** A text with an icon before each die it names, as the books print them. */
const props = defineProps<{ text: string | undefined }>()
const pieces = computed(() => diceText(props.text ?? ''))
const icon = (colour: string) => assetUrl(`assets/templates/discipline-card/icons/dice/${colour}-dice-icon.png`)
</script>

<template>
  <template v-for="(piece, i) in pieces" :key="i"
    ><span v-if="'die' in piece" class="die"
      ><img v-if="icon(piece.die)" :src="icon(piece.die)" alt="" aria-hidden="true" draggable="false" />{{ piece.text }}</span
    ><template v-else>{{ piece.text }}</template></template
  >
</template>

<style scoped>
.die {
  white-space: nowrap;
  font-weight: 600;
}
.die img {
  height: 1.15em;
  width: auto;
  vertical-align: -0.22em;
  margin-right: 0.15em;
}
</style>
