<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { assetUrl } from '@/shared/api/assets'
import { diceText, type TextIcon } from '@/shared/lib/diceText'

/** A text with an icon before each die it names, and the icons the cards print in their text. */
const props = defineProps<{ text: string | undefined }>()
const { t } = useI18n()
const pieces = computed(() => diceText(props.text ?? ''))
const folder = 'assets/templates/discipline-card/icons'
const icon = (colour: string) => assetUrl(`${folder}/dice/${colour}-dice-icon.png`)
/** One-colour symbols take the colour of the text (parchment or banner); the others are pictures. */
const symbols: Partial<Record<TextIcon, string>> = {
  shield: 'combat-symbols/shield-icon',
  book: 'combat-symbols/book-icon',
  star: 'combat-symbols/burst-icon',
  skull: 'combat-symbols/skull',
}
const pictures: Partial<Record<TextIcon, string>> = {
  defense: 'stat-icons-text/defense-icon',
  armor: 'stat-icons-text/armor-text-icon',
  movement: 'stat-icons-text/movement-text-icon',
  melee: 'melee-ranged-text-icons/melee-atk-icon',
  ranged: 'melee-ranged-text-icons/ranged-atk-icon',
  meleeRanged: 'melee-ranged-text-icons/melee-ranged-icon',
}
const picture = (path: string) => assetUrl(`${folder}/${path}.png`)
</script>

<template>
  <template v-for="(piece, i) in pieces" :key="i"
    ><span v-if="'die' in piece" class="die"
      ><img
        v-if="icon(piece.die)"
        :src="icon(piece.die)"
        :alt="piece.text ? '' : piece.die"
        :aria-hidden="piece.text ? 'true' : undefined"
        draggable="false"
      />{{ piece.text }}</span
    ><span v-else-if="'icon' in piece" class="icon"
      ><span
        v-if="symbols[piece.icon]"
        class="symbol"
        role="img"
        :aria-label="t(`textIcon.${piece.icon}`)"
        :title="t(`textIcon.${piece.icon}`)"
        :style="{ '--symbol': `url('${picture(symbols[piece.icon]!)}')` }" /><img
        v-else
        :src="picture(pictures[piece.icon]!)"
        :alt="t(`textIcon.${piece.icon}`)"
        :title="t(`textIcon.${piece.icon}`)"
        draggable="false"
      />{{ piece.text }}</span
    ><template v-else>{{ piece.text }}</template></template
  >
</template>

<style scoped>
.die,
.icon {
  white-space: nowrap;
  font-weight: 600;
}
.die img,
.icon img {
  height: 1.15em;
  width: auto;
  vertical-align: -0.22em;
}
.die img {
  margin-right: 0.15em;
}
.symbol {
  display: inline-block;
  width: 1em;
  height: 1.05em;
  vertical-align: -0.15em;
  background: currentColor;
  mask: var(--symbol) center / contain no-repeat;
  print-color-adjust: exact;
}
</style>
