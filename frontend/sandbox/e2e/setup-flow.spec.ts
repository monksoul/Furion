import { expect, test } from '@playwright/test';
import { mockConsole, mockSetup } from './support/fixtures';

test('首次访问总览直接进入初始化页，不先显示登录页', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await mockSetup(page, { setupRequired: true, setupAvailable: true });
  await page.goto('zh-CN/overview/', { waitUntil: 'domcontentloaded' });
  await expect(page).toHaveURL(/\/zh-CN\/setup\//);
  await expect(page.getByRole('heading', { name: '初始化管理员' })).toBeVisible();
  await expect(page.getByRole('heading', { name: '登录控制台' })).toHaveCount(0);
});
