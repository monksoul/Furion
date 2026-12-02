import { test as base, expect } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { expectNoHorizontalOverflow, openConsole, waitForApi, waitForConsoleReady } from './support/wait';

type Diagnostics = {
  /** 浏览器 error 与 warning 文案 */
  diagnostics: string[];
};

const test = base.extend<Diagnostics>({
  diagnostics: async ({ page }, use) => {
    const messages: string[] = [];
    page.on('console', (message) => {
      if (message.type() === 'error' || message.type() === 'warning') {
        messages.push(message.type() + ': ' + message.text().split('\n')[0]);
      }
    });
    page.on('pageerror', (error) => messages.push('pageerror: ' + error.message));
    await use(messages);
  }
});

/** 各工作区页面路径，不含语言段 */
const workspacePages = [
  'overview',
  'plugins',
  'plugins?view=detail&id=demo',
  'plugins?view=trusted-authors',
  'plugins?view=attention',
  'runtime',
  'runtime?view=config',
  'observe',
  'observe?eventType=Demo.Event',
  'observe?view=logs',
  'observe?view=discovery',
  'observe?view=metrics',
  'account',
  'about'
];

// 每页一条用例，各自独立超时与失败信息
for (const entry of workspacePages) {
  test('工作区无浏览器诊断 · ' + entry, async ({ page, diagnostics }) => {
    const queryIndex = entry.indexOf('?');
    const path = queryIndex >= 0 ? entry.slice(0, queryIndex) : entry;
    const query = queryIndex >= 0 ? entry.slice(queryIndex) : '';
    await mockConsole(page);
    await openConsole(page, 'zh-CN/' + path + '/' + query);
    expect(diagnostics, entry + ' 产生了浏览器诊断：\n' + diagnostics.join('\n')).toEqual([]);
  });
}

test('登录页无浏览器诊断且渲染凭据表单', async ({ page, diagnostics }) => {
  await mockConsole(page, { authenticated: false });
  const frontendRequests: string[] = [];
  page.on('request', (request) => {
    if (new URL(request.url()).pathname.endsWith('/frontend')) frontendRequests.push(request.url());
  });
  // 登录页启动先读认证方式，等 auth/providers 响应
  const providersLoaded = waitForApi(page, (url) => url.pathname.endsWith('/furion/auth/providers'));
  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: /欢迎回来/ })).toBeVisible();
  await expect(page.getByLabel('用户名')).toBeVisible();
  await providersLoaded;
  // /frontend 要认证和 plugins.view，未登录时不能匿名请求
  expect(frontendRequests, '未登录页面匿名请求了 /frontend：' + frontendRequests.join(', ')).toEqual([]);
  expect(diagnostics, '登录页产生了浏览器诊断：\n' + diagnostics.join('\n')).toEqual([]);
});

test('深链刷新保持 query 视图', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/plugins/?view=attention');
  await page.reload({ waitUntil: 'domcontentloaded' });
  await waitForConsoleReady(page);
  await expect(page).toHaveURL(/view=attention/);
  await expect(page.getByRole('heading', { name: '插件' })).toBeVisible();
});

test('375px 无横向溢出', async ({ page }) => {
  await mockConsole(page);
  await page.setViewportSize({ width: 375, height: 812 });
  for (const entry of ['overview', 'plugins', 'observe?view=metrics', 'observe?view=events', 'observe?view=logs', 'runtime?view=config']) {
    // 静态导出用相对资源前缀，控制台路由要带尾斜杠
    // 不带尾斜杠时 _next 资源会 404，页面停在会话恢复的加载面上
    const queryIndex = entry.indexOf('?');
    const path = queryIndex >= 0 ? entry.slice(0, queryIndex) : entry;
    const query = queryIndex >= 0 ? entry.slice(queryIndex) : '';
    await openConsole(page, 'zh-CN/' + path + '/' + query);
    await expectNoHorizontalOverflow(page, entry + ' 在 375px');
  }

  // 窄屏导航要真能用：点「打开导航」出现带工作区链接的抽屉
  await openConsole(page, 'zh-CN/overview/');
  const navToggle = page.getByRole('button', { name: '打开导航' });
  await expect(navToggle).toBeVisible();
  await navToggle.click();
  const drawer = page.locator('dialog[open]');
  await expect(drawer).toBeVisible();
  await expect(drawer.getByRole('link', { name: '插件' })).toBeVisible();
});

test('375px 登录页无横向溢出', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await page.setViewportSize({ width: 375, height: 812 });
  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: /欢迎回来/ })).toBeVisible();
  await expectNoHorizontalOverflow(page, '登录页在 375px');
});

test('主题偏好持久化到根属性', async ({ page }) => {
  await mockConsole(page);
  await page.addInitScript(() => window.localStorage.setItem('furion.sandbox.theme', 'dark'));
  // 首屏内联脚本写 data-theme，等属性而不是等固定时长
  await openConsole(page, 'zh-CN/overview/', { theme: 'dark' });
});
