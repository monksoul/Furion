import { expect, resolveCredentials, test, waitForConsoleReady } from './fixtures';

/** 种子管理员首次登录强制改密：只出现改密门，改密后用新口令进入总览 */

/** 新口令，与 real-host 夹具的改密口令相同 */
const NEW_PASSWORD = 'Furion-E2E-Change-2026!x';

const freshHost = process.env.FURION_FIRST_LOGIN_FRESH === '1';

test.describe('种子管理员首次登录强制改密', () => {
  test.skip(!freshHost, '需要全新隔离宿主：设置 FURION_FIRST_LOGIN_FRESH=1 并单独运行本 spec');

  test('首登只出现强制改密门，改密后用新口令进入总览', async ({ page, diagnostics }) => {
    // 引导探测会被强制改密拒绝，按预期放行
    diagnostics.allowResourceFailure(/\/frontend$/);
    const credentials = resolveCredentials();

    await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
    await page.getByLabel('用户名').fill(credentials.username);
    await page.getByLabel('口令').fill(credentials.password);
    await page.getByRole('button', { name: '登录' }).click();

    await expect(page.getByRole('heading', { name: '当前会话无法使用管理功能' })).toBeVisible({ timeout: 30_000 });
    await expect(page.getByText('当前账号没有执行这次操作所需的权限。')).toHaveCount(0);

    await page.getByLabel(/^当前口令/).fill(credentials.password);
    await page.getByLabel(/^新口令/).fill(NEW_PASSWORD);
    await page.getByLabel(/^确认新口令/).fill(NEW_PASSWORD);
    await page.getByRole('button', { name: '修改口令' }).click();

    await expect(page.getByText('口令已修改，请用新口令重新登录。')).toBeVisible({ timeout: 30_000 });
    await page.getByLabel('用户名').fill(credentials.username);
    await page.getByLabel('口令').fill(NEW_PASSWORD);
    await page.getByRole('button', { name: '登录' }).click();

    await expect(page).toHaveURL(/\/overview\//, { timeout: 30_000 });
    await waitForConsoleReady(page);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('总览');
    await expect(page.getByText('当前账号没有执行这次操作所需的权限。')).toHaveCount(0);
  });
});
