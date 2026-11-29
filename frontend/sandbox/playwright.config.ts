import { defineConfig } from '@playwright/test';

/**
 * mock e2e 配置（静态产物 out/ + 本地静态服务器 + 页面内路由模拟）
 *
 * 并发：不写死 workers，沿用 Playwright 默认（本机 16 逻辑核 → 8 workers）。
 * 历史失败根因是等待策略（一次性串 14 页 + 固定 8s 断言超时 + networkidle），
 * 已改为显式等待（e2e/support/wait.ts）并把长链条拆成独立用例；
 * 在此基础上默认并发连续 3 轮全绿，因此不再固定 workers，也不用 retries 掩盖问题。
 * 如果 CI 机器（核更少、更慢）仍偶发超时，再把 workers 固定为 4：那是稳定性决定，
 * 不是因为用例本身有问题；本机/CI 的验收标准始终是 0 retries × 连续 3 轮全绿。
 *
 * 超时：expect 15s。控制台首屏要先下载并执行客户端 JS，恢复会话后才渲染内容；
 * 8 个浏览器并发冷启动时 8s 会偶发不够（历史失败正是 h1/拒绝态偶发超时）。
 * 15s 覆盖慢机器与并发抖动，同时仍能在页面真正卡死时及时失败。
 */
export default defineConfig({
  testDir: './e2e',
  testMatch: '**/*.spec.ts',
  // 真实宿主与截图任务各有专用配置，不混进 mock 门禁（无真实宿主时会失败）。
  testIgnore: ['**/real-host/**', '**/screens/**'],
  timeout: 60_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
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
