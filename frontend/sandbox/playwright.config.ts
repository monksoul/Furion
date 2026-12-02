import { defineConfig } from '@playwright/test';

/**
 * mock e2e 配置（静态产物 out/ + 本地静态服务器 + 页面内路由模拟）
 *
 * 4 workers 与连续 3 轮 0 retries 是稳定性验收口径。
 * 单步断言上限 15s；页面卡死时用例仍会在 60s 内失败。
 */
export default defineConfig({
  testDir: './e2e',
  testMatch: '**/*.spec.ts',
  // 真实宿主与截图任务各有专用配置，不混进 mock 门禁（无真实宿主时会失败）。
  testIgnore: ['**/real-host/**', '**/screens/**'],
  timeout: 60_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 4,
  reporter: [['list']],
  use: {
    baseURL: 'http://127.0.0.1:4319/furion/',
    trace: 'retain-on-failure'
  },
  webServer: {
    command: 'node e2e/support/static-server.mjs out /furion 4319',
    url: 'http://127.0.0.1:4319/furion/zh-CN/login/',
    reuseExistingServer: true,
    timeout: 30_000
  }
});
