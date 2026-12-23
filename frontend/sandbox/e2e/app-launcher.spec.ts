import { expect, test } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole } from './support/wait';

test.beforeEach(async ({ page }) => {
  await mockConsole(page);
  await page.route('**/furion/demo/**', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'text/html',
      body: '<!doctype html><html><body>Demo application</body></html>',
    });
  });
});

async function enableWindowMode(page: import('@playwright/test').Page): Promise<void> {
  await openConsole(page, 'zh-CN/apps/');
  await page.getByRole('button', { name: '多窗视图' }).click();
}

test('多窗视图下应用分组停靠栏启动器直接打开应用窗口', async ({ page }) => {
  await enableWindowMode(page);
  const dock = page.locator('[data-app-window-dock]');
  await expect(dock).toBeVisible();
  const launcher = dock.getByRole('button', { name: '打开应用窗口' });
  await expect(launcher).toBeVisible();
  await launcher.click();

  const popover = page.getByRole('dialog', { name: '打开应用窗口' });
  await expect(popover).toBeVisible();
  await popover.getByText('Demo', { exact: true }).click();
  await expect(page.locator('.dp-window')).toHaveCount(1);
  await expect(page).toHaveURL(/\/zh-CN\/apps\/$/);
});

test('多窗视图下管理分组停靠栏启动器直接打开应用窗口', async ({ page }) => {
  await enableWindowMode(page);
  const dock = page.locator('[data-app-window-dock]');
  await expect(dock).toBeVisible();

  await openConsole(page, 'zh-CN/overview/');
  await expect(dock).toBeVisible();
  const launcher = dock.getByRole('button', { name: '打开应用窗口' });
  await expect(launcher).toBeVisible();
  await launcher.click();

  const popover = page.getByRole('dialog', { name: '打开应用窗口' });
  await expect(popover).toBeVisible();
  await expect(popover.getByText('全部应用')).toBeVisible();
  await popover.getByText('Demo', { exact: true }).click();
  await expect(dock).toBeVisible();
  const launcherButton = dock.getByRole('button', { name: '打开应用窗口' });
  await expect(launcherButton).toBeVisible();
  await expect(page.locator('.dp-window')).toHaveCount(1);
  await expect(page).toHaveURL(/\/zh-CN\/overview\/$/);

  await launcherButton.click({ button: 'right' });
  const menu = page.getByRole('menu');
  await expect(menu).toBeVisible();
  await expect(menu.getByRole('menuitem', { name: '最小化所有' })).not.toHaveAttribute('aria-disabled', 'true');
  await expect(menu.getByRole('menuitem', { name: '关闭所有' })).not.toHaveAttribute('aria-disabled', 'true');
  await expect(menu.getByRole('menuitem', { name: '打开所有' })).toHaveAttribute('aria-disabled', 'true');
  await page.keyboard.press('Escape');
});

test('多窗视图下插件详情的在应用中打开直接打开窗口', async ({ page }) => {
  await enableWindowMode(page);
  await openConsole(page, 'zh-CN/plugins/?view=detail&id=demo');

  await page.getByRole('button', { name: '在应用中打开' }).click();
  await expect(page.locator('[data-app-window-dock]')).toBeVisible();
  await expect(page.locator('.dp-window')).toHaveCount(1);
  await expect(page).toHaveURL(/\/zh-CN\/plugins\/\?view=detail&id=demo$/);
});

test('点击品牌标识打开应用页面', async ({ page }) => {
  await openConsole(page, 'zh-CN/overview/');
  await page
    .getByRole('banner')
    .getByRole('link', { name: /Furion Sandbox/ })
    .click();
  await expect(page).toHaveURL(/\/furion\/zh-CN\/apps\/$/);
});
