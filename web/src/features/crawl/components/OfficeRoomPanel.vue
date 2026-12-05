<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import QRCode from 'qrcode'
import Button from 'primevue/button'
import Message from 'primevue/message'
import { joinUrls } from '@/features/room/lib/room'
import type { OfficeRoomView } from '../api/officeApi'
import { useOfficeRoomChange } from '../api/queries'

/** The office room (crawl-spec C8): the players join with the code or the QR code, and vote for a contract. */
const props = defineProps<{ id: string; room: OfficeRoomView | null | undefined; titles: Record<string, string> }>()
const { t } = useI18n()
const change = useOfficeRoomChange(() => props.id)
const open = computed(() => props.room?.status === 'open')
const urls = computed(() =>
  props.room && open.value ? joinUrls(props.room.code, props.room.lanAddresses, window.location) : [],
)
const qr = ref<string>()
watch(
  () => urls.value[0],
  async (value) => {
    qr.value = value ? await QRCode.toDataURL(value, { margin: 1, width: 320 }) : undefined
  },
  { immediate: true },
)
</script>

<template>
  <section class="office-room" :aria-label="t('crawl.room.title')">
    <div class="row">
      <strong>{{ t('crawl.room.title') }}</strong>
      <Button
        v-if="!open"
        icon="pi pi-mobile"
        :label="t('crawl.room.open')"
        size="small"
        :loading="change.isPending.value"
        @click="change.mutate(true)"
      />
      <Button
        v-else
        :label="t('crawl.room.close')"
        severity="secondary"
        size="small"
        text
        @click="change.mutate(false)"
      />
    </div>
    <template v-if="room && open">
      <div class="row">
        <img v-if="qr" :src="qr" :alt="t('room.gm.qr')" class="qr" />
        <div>
          <p class="code">{{ room.code }}</p>
          <p v-for="url in urls" :key="url" class="hint">{{ url }}</p>
        </div>
      </div>
      <p v-if="!room.seats.length" class="hint">{{ t('crawl.room.empty') }}</p>
      <ul v-else class="seats">
        <li v-for="seat in room.seats" :key="seat.id">
          <span class="dot" :style="{ background: `var(--p-${seat.color}-500, ${seat.color})` }" />
          {{ seat.displayName }} :
          <em>{{ seat.vote ? (titles[seat.vote] ?? seat.vote) : t('crawl.room.noVote') }}</em>
        </li>
      </ul>
    </template>
    <Message v-if="change.error.value" severity="error">{{ change.error.value.message }}</Message>
  </section>
</template>

<style scoped>
.office-room {
  display: grid;
  gap: 0.5rem;
  padding: 0.75rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: 0.5rem;
}
.row {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  flex-wrap: wrap;
}
.qr {
  width: 7rem;
  height: 7rem;
}
.code {
  margin: 0;
  font-size: 1.6rem;
  font-weight: 700;
  letter-spacing: 0.15em;
}
.hint {
  margin: 0;
  color: var(--p-text-muted-color);
  font-size: 0.85rem;
}
.seats {
  list-style: none;
  padding: 0;
  margin: 0;
}
.dot {
  display: inline-block;
  width: 0.7rem;
  height: 0.7rem;
  border-radius: 50%;
  margin-right: 0.25rem;
}
</style>
