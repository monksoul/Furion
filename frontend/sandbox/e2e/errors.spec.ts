import { test, expect } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { waitForConsoleShell } from './support/wait';

test('未知路由返回主题化双语 404 页并提供返回入口', async ({ page }) => {
  const response = await page.goto('zh-CN/unknown-route/', { waitUntil: 'domcontentloaded' });
  expect(response?.status()).toBe(404);
  // 404 页由静态宿主的 404.html 承接，等页面标题出现即可，不依赖时长。
  await expect(page.getByRole('heading', { name: /页面不存在/ })).toBeVisible();
  await expect(page.getByText('Page not found')).toBeVisible();
  const overview = page.getByRole('link', { name: '返回控制台' });
  await expect(overview).toHaveAttribute('href', /\/zh-CN\/overview\/$/);
});

test('无权限访问工作区时就地说明所需权限与返回入口', async ({ page }) => {
  await mockConsole(page, { permissions: [] });
  await page.goto('zh-CN/plugins/', { waitUntil: 'domcontentloaded' });
  // 拒绝态由已认证会话派生：先等会话恢复与外壳渲染，再断言 Banner（无权限视图没有 h1）。
  await waitForConsoleShell(page);
  await expect(page.getByText('无权访问')).toBeVisible();
  await expect(page.getByText('furion-sandbox.plugins.view')).toBeVisible();
  await expect(page.getByRole('button', { name: '返回首页' })).toBeVisible();
});
