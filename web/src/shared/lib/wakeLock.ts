import { onBeforeUnmount, watch } from 'vue'

type Lock = { release: () => Promise<void> }

/**
 * Browsers give the Screen Wake Lock to secure pages only, and a tablet reaches this computer over http: there, a tiny
 * silent video is played instead, which keeps most screens on. It may need a first touch to start.
 */
function playSilently(): Lock | undefined {
  const canvas = document.createElement('canvas')
  const drawing = typeof canvas.captureStream === 'function' ? canvas.getContext('2d') : null
  if (!drawing) return undefined
  canvas.width = canvas.height = 2
  const video = document.createElement('video')
  video.muted = true
  video.playsInline = true
  video.setAttribute('aria-hidden', 'true')
  // On the page and shown, or it does not count as watched
  video.style.cssText = 'position:fixed;right:0;bottom:0;width:2px;height:2px;opacity:0.01;pointer-events:none'
  video.srcObject = canvas.captureStream(1)
  let on = false
  const frame = setInterval(() => drawing.fillRect(0, 0, (on = !on) ? 1 : 2, 1), 1000)
  const play = () => void video.play().catch(() => undefined)
  document.body.append(video)
  document.addEventListener('pointerdown', play)
  play()
  return {
    release: async () => {
      clearInterval(frame)
      document.removeEventListener('pointerdown', play)
      for (const track of (video.srcObject as MediaStream).getTracks()) track.stop()
      video.remove()
    },
  }
}

/** The screen stays on while the page is shown and the setting is on; released otherwise. */
export function useWakeLock(settings: { keepAwake: boolean } = { keepAwake: true }) {
  let lock: Lock | undefined
  let video: Lock | undefined
  async function update() {
    const wakeLock = (navigator as Navigator & { wakeLock?: { request: (type: 'screen') => Promise<Lock> } }).wakeLock
    if (!settings.keepAwake) {
      await Promise.all([lock?.release().catch(() => undefined), video?.release()])
      lock = video = undefined
    } else if (document.visibilityState === 'visible') {
      if (!wakeLock) video ??= playSilently()
      else if (!lock) {
        try {
          lock = await wakeLock.request('screen')
        } catch {
          lock = undefined
        }
      }
    }
  }
  // The browser drops the lock when the page is hidden: taken again when it comes back
  const onVisibility = () => {
    if (document.visibilityState === 'hidden') lock = undefined
    void update()
  }
  document.addEventListener('visibilitychange', onVisibility)
  watch(
    () => settings.keepAwake,
    () => void update(),
    { immediate: true },
  )
  onBeforeUnmount(() => {
    document.removeEventListener('visibilitychange', onVisibility)
    void lock?.release().catch(() => undefined)
    void video?.release()
  })
}
