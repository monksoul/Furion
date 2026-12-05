import { defineConfig, devices } from '@playwright/test';

/**
 * 真实宿主 e2e 配置
 *
 * 与 `playwright.config.ts`（mock 静态服务器）保持隔离：只跑 `e2e/real-host/**`，
 * 指向真实示例宿主的控制台，超时放宽并保留失败 trace。
 *
 * 宿主地址与前缀：
 * - `FURION_HOST_URL`  宿主源地址，默认 `http://127.0.0.1:5120`
 * - `FURION_HOST_PORT` 只给端口时拼出 `http://127.0.0.1:<port>`
 * - `FURION_PREFIX`    路由前缀，默认 `/furion`；非默认前缀专项用 `/admin` 之类的值
 *
 * 宿主生命周期：
 * - 默认由 `scripts/real-host-start.mjs` 自动拉起（隔离临时数据目录、全新种子管理员）；
 * - 已经有健康宿主时直接复用（`reuseExistingServer`），此时需自行用环境变量提供凭据；
 * - `FURION_REAL_HOST_MANAGED=0` 时完全不管理宿主，只做断言。
 *
 * 运行：
 *   pnpm exec playwright test -c playwright.real-host.config.ts
 *   FURION_PREFIX=/admin FURION_HOST_PORT=5121 pnpm exec playwright test -c playwright.real-host.config.ts
 */
const hostPort = process.env.FURION_HOST_PORT ?? '5120';
const hostUrl = (process.env.FURION_HOST_URL ?? `http://127.0.0.1:${hostPort}`).replace(/\/+$/, '');
const prefix = normalizePrefix(process.env.FURION_PREFIX ?? '/furion');
const baseURL = hostUrl + prefix + '/';
const managed = process.env.FURION_REAL_HOST_MANAGED !== '0';

/** 把前缀规范为 `/{segment}` 形式（无末尾斜杠）。 */
function normalizePrefix(value: string): string {
  const trimmed = value.trim();
  if (trimmed.length === 0) return '/furion';
  const withLeading = trimmed.startsWith('/') ? trimmed : '/' + trimmed;
  return withLeading.replace(/\/+$/, '') || '/furion';
}

const webServer = managed
  ? {
      command: 'node scripts/real-host-start.mjs',
      url: baseURL + 'zh-CN/login/',
      reuseExistingServer: true,
      timeout: 150_000,
      stdout: 'pipe' as const,
      stderr: 'pipe' as const,
    }
  : undefined;

export default defineConfig({
  testDir: './e2e/real-host',
  testMatch: '**/*.spec.ts',
  timeout: 120_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list']],
  outputDir: 'test-results/real-host',
  use: {
    baseURL,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    video: 'off',
    actionTimeout: 20_000,
    navigationTimeout: 45_000,
    locale: 'zh-CN',
    viewport: { width: 1440, height: 900 },
  },
  webServer,
  projects: [
    {
      name: 'real-host-chromium',
      use: { ...devices['Desktop Chrome'] },
    },
  ],
});
