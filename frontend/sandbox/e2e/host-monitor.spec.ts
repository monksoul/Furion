import { expect, test } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { expectNoHorizontalOverflow, openConsole } from './support/wait';

test('Runtime resources shows hardware, system, application, and trend in order', async ({ page }) => {
  await mockConsole(page, { permissions: ['furion-sandbox.host.view'] });
  await openConsole(page, 'zh-CN/runtime/?view=monitor');

  await expect(page.getByRole('radio', { name: '资源' })).toBeChecked();
  await expect(page.getByRole('heading', { name: '硬件资源' })).toBeVisible();
  await expect(page.locator('h2')).toHaveText(['硬件资源', '系统信息', '应用信息', '采样趋势']);
  await expect(page.getByRole('heading', { name: '磁盘占用' })).toBeVisible();
  await expect(page.getByRole('heading', { name: '系统信息' })).toBeVisible();
  await expect(page.getByRole('heading', { name: '应用信息' })).toBeVisible();
  const systemBox = await page.getByRole('heading', { name: '系统信息' }).boundingBox();
  const applicationBox = await page.getByRole('heading', { name: '应用信息' }).boundingBox();
  expect(systemBox).not.toBeNull();
  expect(applicationBox).not.toBeNull();
  expect(applicationBox!.x).toBeGreaterThan(systemBox!.x);
  expect(Math.abs(applicationBox!.y - systemBox!.y)).toBeLessThan(2);
  const osLabelBox = await page.getByText('操作系统', { exact: true }).boundingBox();
  const architectureLabelBox = await page.getByText('架构', { exact: true }).boundingBox();
  expect(osLabelBox).not.toBeNull();
  expect(architectureLabelBox).not.toBeNull();
  expect(architectureLabelBox!.y).toBeGreaterThan(osLabelBox!.y);
  await expect(page.getByText('prod-host')).toBeVisible();
  await expect(page.getByText('Ubuntu 24.04 LTS')).toBeVisible();
  await expect(page.getByText('内核版本')).toBeVisible();
  await expect(page.getByText('6.8.0-45-generic')).toBeVisible();
  await expect(page.getByText('系统运行时长')).toBeVisible();
  await expect(page.getByText('3天 5小时')).toBeVisible();
  await expect(page.getByText('12.5%').first()).toBeVisible();
  await expect(page.getByText('进程数')).toBeVisible();
  await expect(page.getByText('8 核 · 16 线程')).toBeVisible();
  await expect(page.getByText('371')).toBeVisible();
  await expect(page.getByText('资源占用')).toBeVisible();
  await expect(page.getByText('CPU 使用率 3.7%')).toBeVisible();
  await expect(page.getByText('内存占用 256 MB')).toBeVisible();
  await expect(page.getByRole('heading', { name: '采样趋势' })).toBeVisible();
  await expect(page.locator('.recharts-wrapper')).toHaveCount(1);
  await expect(page.locator('.recharts-scatter')).toHaveCount(2);
  await expect(page.locator('.recharts-scatter-line')).toHaveCount(2);
  await expect(page.locator('.recharts-scatter-symbol').first()).toBeVisible();
  const chartBox = await page.locator('.recharts-wrapper').boundingBox();
  expect(chartBox).not.toBeNull();
  expect(chartBox!.height).toBeLessThanOrEqual(150);
  await page.locator('.recharts-scatter-symbol').first().hover();
  const tooltip = page.locator('.recharts-tooltip-wrapper');
  await expect(tooltip).toBeVisible();
  await expect(tooltip).toContainText('CPU 使用率');
  await expect(tooltip).toContainText('内存占用');
  await expect(tooltip).not.toContainText('x:');
  await expect(page.getByText('最新 CPU 12.5%，内存 50%')).toBeVisible();
  await expectNoHorizontalOverflow(page, 'host monitor');
  await page.setViewportSize({ width: 375, height: 800 });
  await expectNoHorizontalOverflow(page, 'host monitor mobile');
});

test('Runtime host monitor is hidden without host.view permission', async ({ page }) => {
  await mockConsole(page, { permissions: ['furion-sandbox.settings.view'] });
  await openConsole(page, 'zh-CN/runtime/?view=monitor');

  await expect(page.getByText('缺少查看资源的权限')).toBeVisible();
  await expect(page.getByRole('heading', { name: '系统信息' })).not.toBeVisible();
});
