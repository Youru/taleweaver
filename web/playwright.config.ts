import { mkdtempSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { defineConfig } from '@playwright/test'

// End-to-end: the real API on the repository content (saves in a temporary folder) and the Vite dev server.
// TALEWEAVER_E2E_API_PORT / TALEWEAVER_E2E_WEB_PORT: another run (another session) may hold the usual ports.
const apiPort = Number(process.env.TALEWEAVER_E2E_API_PORT ?? 5146)
const webPort = Number(process.env.TALEWEAVER_E2E_WEB_PORT ?? 5174)
const saves = mkdtempSync(join(tmpdir(), 'taleweaver-e2e-'))
// Scenarios made in the workshop during the tests: never in the repository.
const homebrew = mkdtempSync(join(tmpdir(), 'taleweaver-e2e-homebrew-'))
// The game's content: TALEWEAVER_CONTENT_ROOT, or the repository around taleweaver/. The specs are written for it.
const repositoryRoot = process.env.TALEWEAVER_CONTENT_ROOT ?? fileURLToPath(new URL('../..', import.meta.url))

export default defineConfig({
  testDir: 'e2e',
  fullyParallel: false,
  workers: 1,
  use: { baseURL: `http://localhost:${webPort}`, channel: 'msedge', locale: 'fr-FR' },
  webServer: [
    {
      // Built apart (obj/e2e): an API already running from bin/ (the GM's own) keeps its files locked.
      command: `dotnet run --project ../src/Taleweaver.Api --artifacts-path ../obj/e2e${apiPort === 5146 ? '' : `-${apiPort}`} --no-launch-profile --urls http://localhost:${apiPort}`,
      url: `http://localhost:${apiPort}/api/packs`,
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        Content__RootPath: repositoryRoot,
        Content__SavesPath: saves,
        Content__HomebrewDirectory: homebrew,
      },
      timeout: 120_000,
      reuseExistingServer: false,
    },
    {
      command: 'npx vite',
      url: `http://localhost:${webPort}`,
      env: { TALEWEAVER_API_URL: `http://localhost:${apiPort}`, TALEWEAVER_WEB_PORT: String(webPort) },
      reuseExistingServer: false,
    },
  ],
})
