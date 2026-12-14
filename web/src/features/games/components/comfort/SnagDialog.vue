<script setup lang="ts">
import { nextTick, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'

/** Something got in the way: one tap keeps where it was, words are welcome but not needed. Read after the evening. */
const open = defineModel<boolean>('open', { required: true })
defineProps<{ where: string; busy: boolean }>()
const emit = defineEmits<{ keep: [text: string] }>()
const { t } = useI18n()
const text = ref('')
const field = useTemplateRef<HTMLTextAreaElement>('field')

watch(open, (shown) => {
  if (!shown) return
  text.value = ''
  void nextTick(() => field.value?.focus())
})
function keep() {
  emit('keep', text.value.trim())
  open.value = false
}
</script>

<template>
  <Dialog v-model:visible="open" modal :header="t('comfort.snag.title')" :style="{ width: 'min(30rem, 96vw)' }">
    <form @submit.prevent="keep">
      <p>{{ where }}</p>
      <textarea
        ref="field"
        v-model="text"
        rows="3"
        maxlength="2000"
        :placeholder="t('comfort.snag.placeholder')"
        :aria-label="t('comfort.snag.placeholder')"
        @keydown.enter.exact.prevent="keep"
      />
      <Button type="submit" :label="t('comfort.snag.keep')" icon="pi pi-check" :disabled="busy" />
    </form>
  </Dialog>
</template>

<style scoped>
form {
  display: grid;
  gap: 0.75rem;
  justify-items: start;
}
p {
  margin: 0;
  font-size: 0.9rem;
  color: var(--p-text-muted-color);
}
textarea {
  box-sizing: border-box;
  width: 100%;
  padding: 0.5rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: var(--p-content-border-radius);
  background: var(--p-content-background);
  color: inherit;
  font: inherit;
}
</style>
