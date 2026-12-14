import { expect, test, type Page } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole, READY_TIMEOUT } from './support/wait';

function packageFile() {
  return { name: 'demo.fpkg', mimeType: 'application/octet-stream', buffer: Buffer.from('mock-package') };
}

async function clickApproveAndRetry(page: Page): Promise<void> {
  const dialog = page.locator('dialog[open]');
  const inDialog = dialog.getByRole('button', { name: '信任作者并重试' });
  const pageLevel = page.getByRole('button', { name: '信任作者并重试' });

  const inDialogVisible = await inDialog
    .first()
    .waitFor({ state: 'visible', timeout: 5_000 })
    .then(() => true)
    .catch(() => false);
  if (inDialogVisible) {
    await inDialog.first().click();
    return;
  }

  if ((await dialog.count()) > 0) {
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
  }
  await expect(pageLevel.first(), '未找到「信任作者并重试」按钮').toBeVisible({ timeout: READY_TIMEOUT });
  await pageLevel.first().click();
}

test('受信拒绝后批准并重试时带 approve 参数', async ({ page }) => {
  await mockConsole(page, { upload: 'trust-denied' });
  await openConsole(page, 'zh-CN/plugins/?view=install');
  await page.locator('input[type="file"]').setInputFiles(packageFile());
  const approval = page.waitForRequest(
    (request) =>
      request.method() === 'POST' &&
      request.url().includes('/furion/plugins') &&
      request.url().includes('approve=true'),
  );
  await page.getByRole('button', { name: '开始安装' }).click();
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
  await expect(page.locator('input[type="file"]')).toBeVisible();
});

test('缺少受信权限时不显示特权选项并说明原因', async ({ page }) => {
  await mockConsole(page, {
    permissions: ['furion-sandbox.plugins.view', 'furion-sandbox.plugins.install'],
  });
  await openConsole(page, 'zh-CN/plugins/?view=install');
  await expect(page.getByText('未签名包和系统插件替换还需受信作者权限，联系管理员。')).toBeVisible();
  await expect(page.getByText('允许未签名包')).toHaveCount(0);
});
