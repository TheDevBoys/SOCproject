import { defineConfig } from '@playwright/test'
import { randomUUID } from 'node:crypto'

process.env.E2E_KEY ??= randomUUID()

export default defineConfig({
  testDir: './e2e',
  testMatch: '**/*.e2e.ts',
  workers: 1,
  forbidOnly: true,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: 'http://127.0.0.1:3410',
    screenshot: 'only-on-failure',
    trace: 'retain-on-failure',
    viewport: { width: 1440, height: 960 },
  },
  webServer: [
    {
      command: 'dotnet run --project ../backend/ScreenTests',
      url: 'http://127.0.0.1:3412/ready',
      timeout: 180000,
      gracefulShutdown: { signal: 'SIGTERM', timeout: 15000 },
    },
    {
      command: 'npm run build && npm run start -- -p 3410 -H 127.0.0.1',
      env: { API_URL: 'http://127.0.0.1:3411' },
      url: 'http://127.0.0.1:3410/login',
      timeout: 120000,
    },
  ],
})
