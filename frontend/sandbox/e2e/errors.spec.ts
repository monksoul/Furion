import { test, expect } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { waitForConsoleShell } from './support/wait';

test('未知路由返回主题化双语 404 页并提供返回入口', async ({ page }) => {
  const response = await page.goto('zh-CN/unknown-route/', { waitUntil: 'domcontentloaded' });
  expect(response?.status()).toBe(404);
  await expect(page.getByRole('heading', { name: /页面不存在/ })).toBeVisible();
  await expect(page.getByText('Page not found')).toBeVisible();
  const overview = page.getByRole('link', { name: '返回控制台' });
  await expect(overview).toHaveAttribute('href', /\/zh-CN\/overview\/$/);
});

test('无权限访问工作区时就地说明所需权限与返回入口', async ({ page }) => {
  await mockConsole(page, { permissions: [] });
  await page.goto('zh-CN/plugins/', { waitUntil: 'domcontentloaded' });
  await waitForConsoleShell(page);
  await expect(page.getByText('无权访问', { exact: true })).toBeVisible();
  await expect(page.getByText('furion-sandbox.plugins.view')).toBeVisible();
  await expect(page.getByRole('button', { name: '返回首页' })).toBeVisible();
});
