import { test as base, expect } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { expectNoHorizontalOverflow, openConsole, waitForApi, waitForConsoleReady } from './support/wait';

type Diagnostics = {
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
  },
});

const workspacePages = [
  'overview',
  'plugins',
  'plugins?view=detail&id=demo',
  'plugins?view=trusted-authors',
  'plugins?view=attention',
  'plugins?view=audits',
  'runtime',
  'runtime?view=config',
  'observe',
  'observe?eventType=Demo.Event',
  'observe?view=logs',
  'observe?view=discovery',
  'observe?view=metrics',
  'account',
  'about',
];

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

test('总览页显示实时日期与时间', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/overview/');
  await expect(page.getByText(/^\d{2}:\d{2}$/)).toBeVisible();
});

test('移动端总览不显示实时时钟', async ({ page }) => {
  await mockConsole(page);
  await page.setViewportSize({ width: 375, height: 812 });
  await openConsole(page, 'zh-CN/overview/');
  await expect(page.getByText(/^\d{2}:\d{2}$/)).toHaveCount(0);
});

test('主题切换只保留在账户偏好中', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/account/');
  await expect(page.getByRole('button', { name: '主题' })).toHaveCount(0);
  await expect(page.getByText('主题', { exact: true })).toBeVisible();
});

test('登录页无浏览器诊断且渲染凭据表单', async ({ page, diagnostics }) => {
  await mockConsole(page, { authenticated: false });
  const frontendRequests: string[] = [];
  page.on('request', (request) => {
    if (new URL(request.url()).pathname.endsWith('/frontend')) frontendRequests.push(request.url());
  });
  const providersLoaded = waitForApi(page, (url) => url.pathname.endsWith('/furion/auth/providers'));
  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: /登录控制台/ })).toBeVisible();
  await expect(page.getByRole('textbox', { name: /^用户名/ })).toBeVisible();
  await providersLoaded;
  expect(frontendRequests, '未登录页面匿名请求了 /frontend：' + frontendRequests.join(', ')).toEqual([]);
  expect(diagnostics, '登录页产生了浏览器诊断：\n' + diagnostics.join('\n')).toEqual([]);
});

test('审计视图按 outcome 单条呈现 Host.Restart 失败', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/plugins/?view=audits');

  const restartRows = page.getByRole('row').filter({ hasText: 'Host.Restart' });
  await expect(restartRows).toHaveCount(1);
  await expect(restartRows.getByText('异常')).toBeVisible();
  await expect(page.getByText('已受理')).toHaveCount(0);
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
  for (const entry of [
    'overview',
    'plugins',
    'observe?view=metrics',
    'observe?view=events',
    'observe?view=logs',
    'runtime?view=config',
  ]) {
    const queryIndex = entry.indexOf('?');
    const path = queryIndex >= 0 ? entry.slice(0, queryIndex) : entry;
    const query = queryIndex >= 0 ? entry.slice(queryIndex) : '';
    await openConsole(page, 'zh-CN/' + path + '/' + query);
    await expectNoHorizontalOverflow(page, entry + ' 在 375px');
  }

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
  await expect(page.getByRole('heading', { name: /登录控制台/ })).toBeVisible();
  await expectNoHorizontalOverflow(page, '登录页在 375px');
});

test('主题偏好持久化到根属性', async ({ page }) => {
  await mockConsole(page);
  await page.addInitScript(() => window.localStorage.setItem('furion.sandbox.theme', 'dark'));
  await openConsole(page, 'zh-CN/overview/', { theme: 'dark' });
});
