import { expect, resolveCredentials, test, waitForConsoleReady } from './fixtures';

const NEW_PASSWORD = 'Furion-E2E-Change-2026!x';

const freshHost = process.env.FURION_FIRST_LOGIN_FRESH === '1';

test.describe('种子管理员首次登录强制改密', () => {
  test.skip(!freshHost, '需要全新隔离宿主：设置 FURION_FIRST_LOGIN_FRESH=1 并单独运行本 spec');

  test('首登只出现强制改密门，改密后用新口令进入总览', async ({ page, diagnostics }) => {
    diagnostics.allowResourceFailure(/\/frontend$/);
    const credentials = resolveCredentials();

    await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
    await page.getByRole('textbox', { name: /^用户名/ }).fill(credentials.username);
    await page.getByLabel('口令').fill(credentials.password);
    await page.getByRole('button', { name: '登录' }).click();

    await expect(page.getByRole('heading', { name: '管理功能暂不可用' })).toBeVisible({ timeout: 30_000 });
    await expect(page.getByText('缺少执行此操作的权限。')).toHaveCount(0);

    await page.getByLabel(/^当前口令/).fill(credentials.password);
    await page.getByLabel(/^新口令/).fill(NEW_PASSWORD);
    await page.getByLabel(/^确认新口令/).fill(NEW_PASSWORD);
    await page.getByRole('button', { name: '修改口令' }).click();

    await expect(page.getByText('口令已修改，请用新口令重新登录。')).toBeVisible({ timeout: 30_000 });
    await page.getByRole('textbox', { name: /^用户名/ }).fill(credentials.username);
    await page.getByLabel('口令').fill(NEW_PASSWORD);
    await page.getByRole('button', { name: '登录' }).click();

    await expect(page).toHaveURL(/\/overview\//, { timeout: 30_000 });
    await waitForConsoleReady(page);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('总览');
    await expect(page.getByText('缺少执行此操作的权限。')).toHaveCount(0);
  });
});
