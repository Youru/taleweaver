import { fileURLToPath } from 'node:url'
import type { PlaywrightTestConfig } from '@playwright/test'
import base from './playwright.config'

// The audit of the GM's screen (ux-audit/), on the demonstration content: reports and pictures in ../obj/ux-audit.
// npm run ux:audit
const demo = fileURLToPath(new URL('../demo', import.meta.url))
const servers = Array.isArray(base.webServer) ? base.webServer : base.webServer ? [base.webServer] : []

export default {
  ...base,
  testDir: 'ux-audit',
  webServer: servers.map((server) =>
    server.env && 'Content__RootPath' in server.env
      ? { ...server, env: { ...server.env, Content__RootPath: demo } }
      : server,
  ),
} satisfies PlaywrightTestConfig
