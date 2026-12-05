import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './e2e',
  testMatch: '**/*.spec.ts',
  testIgnore: ['**/real-host/**', '**/screens/**'],
  timeout: 60_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 4,
  reporter: [['list']],
  use: {
    baseURL: 'http://127.0.0.1:4319/furion/',
    trace: 'retain-on-failure',
  },
  webServer: {
    command: 'node e2e/support/static-server.mjs out /furion 4319',
    url: 'http://127.0.0.1:4319/furion/zh-CN/login/',
    reuseExistingServer: true,
    timeout: 30_000,
  },
});
