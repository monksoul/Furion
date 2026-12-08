import { expect, test } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole } from './support/wait';

test('移动端模态可滚动且关闭入口可见', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await mockConsole(page);
  await openConsole(page, 'zh-CN/account/');
  await page.getByRole('button', { name: '查看能力详情' }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  const close = dialog.getByRole('button', { name: '关闭' }).first();
  await expect(close).toBeVisible();
  const content = dialog.locator('.astryx-layout-content');
  await expect(content).toBeVisible();
  const before = await content.evaluate((el) => ({ top: el.scrollTop, h: el.clientHeight, sh: el.scrollHeight }));
  expect(before.sh).toBeGreaterThan(before.h);
  await content.hover();
  await page.mouse.wheel(0, 600);
  await expect.poll(() => content.evaluate((el) => el.scrollTop)).toBeGreaterThan(0);
  await close.click();
  await expect(dialog).toBeHidden();
});

test('移动端快捷键对话框关闭入口可见', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await mockConsole(page);
  await openConsole(page, 'zh-CN/overview/');
  await page.keyboard.press('?');
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  await expect(dialog.getByRole('button', { name: '关闭' }).first()).toBeVisible();
});
