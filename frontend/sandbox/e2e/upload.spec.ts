import { expect, test, type Page } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole, READY_TIMEOUT } from './support/wait';

/** 构造一个内存中的 .fpkg 文件。 */
function packageFile() {
  return { name: 'demo.fpkg', mimeType: 'application/octet-stream', buffer: Buffer.from('mock-package') };
}

/**
 * 点击「批准并重试」
 *
 * 信任冲突会异步打开任务托盘（原生 dialog，aria-modal）；页内任务卡与托盘卡片都可能渲染同名按钮，
 * 且实现可能在托盘打开时隐藏页内卡片。因此先优先点 dialog[open] 内的按钮，
 * 等不到（还没挂载或该实现不弹托盘）再关掉遮挡的抽屉，退回页面级按钮。
 *
 * @param page 页面
 */
async function clickApproveAndRetry(page: Page): Promise<void> {
  const dialog = page.locator('dialog[open]');
  const inDialog = dialog.getByRole('button', { name: '批准并重试' });
  const pageLevel = page.getByRole('button', { name: '批准并重试' });

  // 托盘是动态加载的抽屉：先给它一个明确窗口，出现即点抽屉内按钮（抽屉打开时页面级按钮会被拦截）。
  const inDialogVisible = await inDialog
    .first()
    .waitFor({ state: 'visible', timeout: 5_000 })
    .then(() => true)
    .catch(() => false);
  if (inDialogVisible) {
    await inDialog.first().click();
    return;
  }

  // 抽屉打开了但没有给出动作按钮：先关闭，避免 aria-modal 挡住页面级按钮。
  if ((await dialog.count()) > 0) {
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
  }
  await expect(pageLevel.first(), '未找到「批准并重试」按钮').toBeVisible({ timeout: READY_TIMEOUT });
  await pageLevel.first().click();
}

test('受信拒绝后批准并重试时带 approve 参数', async ({ page }) => {
  await mockConsole(page, { upload: 'trust-denied' });
  await openConsole(page, 'zh-CN/plugins/?view=install');
  await page.locator('input[type="file"]').setInputFiles(packageFile());
  const approval = page.waitForRequest((request) => request.method() === 'POST' && request.url().includes('/furion/plugins') && request.url().includes('approve=true'));
  await page.getByRole('button', { name: '开始安装' }).click();
  // 信任拒绝由页内卡片与任务托盘同时呈现（实现可能只留托盘），以“出现任意一处”为准。
  await expect(page.getByText('作者不受信').first()).toBeVisible();
  await clickApproveAndRetry(page);
  await approval;
  await expect(page).toHaveURL(/view=detail/);
});

test('上传超限显示专用提示', async ({ page }) => {
  await mockConsole(page, { upload: 'too-large' });
  await openConsole(page, 'zh-CN/plugins/?view=install');
  await page.locator('input[type="file"]').setInputFiles(packageFile());
  await page.getByRole('button', { name: '开始安装' }).click();
  await expect(page.getByText('插件包超过宿主允许的上传上限。').first()).toBeVisible();
  // 失败后表单仍可重新选择文件再次提交。
  await expect(page.locator('input[type="file"]')).toBeVisible();
});

test('缺少受信权限时不显示特权选项并说明原因', async ({ page }) => {
  await mockConsole(page, {
    permissions: ['furion-sandbox.plugins.view', 'furion-sandbox.plugins.install']
  });
  await openConsole(page, 'zh-CN/plugins/?view=install');
  await expect(page.getByText('未签名包与系统插件替换还需要受信作者权限；需要这些选项时请联系管理员。')).toBeVisible();
  await expect(page.getByText('允许未签名包')).toHaveCount(0);
});
