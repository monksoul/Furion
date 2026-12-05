import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './e2e/screens',
  testMatch: '**/*.spec.ts',
  timeout: 180_000,
  expect: { timeout: 8_000 },
  fullyParallel: false,
  workers: 1,
  reporter: [['list']],
  use: {
    baseURL: 'http://127.0.0.1:4319/furion/',
    trace: 'off',
    screenshot: 'off',
  },
  webServer: {
    command: 'node e2e/support/static-server.mjs out /furion 4319',
    url: 'http://127.0.0.1:4319/furion/zh-CN/login/',
    reuseExistingServer: true,
    timeout: 30_000,
  },
});
