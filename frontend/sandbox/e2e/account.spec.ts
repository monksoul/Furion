import { expect, test } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole } from './support/wait';

/** 密码框在可访问名后面带 Required，用前缀正则匹配，避免与「确认新口令」混淆。 */
const currentPassword = (page: import('@playwright/test').Page) => page.getByRole('textbox', { name: /^当前口令/ });
const newPassword = (page: import('@playwright/test').Page) => page.getByRole('textbox', { name: /^新口令/ });
const confirmPassword = (page: import('@playwright/test').Page) => page.getByRole('textbox', { name: /^确认新口令/ });

test('自助改密成功后回到登录页并提示重新登录', async ({ page }) => {
  await mockConsole(page);

  // 改密成功后服务端吊销全部令牌：只在提交之后让刷新失败，
  // 否则页面首次启动就会因刷新 401 跳到登录页，表单根本没机会渲染。
  let revoked = false;
  await page.route('**/furion/auth/furion-identity/refresh', async (route) => {
    if (!revoked) {
      await route.fallback();
      return;
    }
    await route.fulfill({
      status: 401,
      contentType: 'application/problem+json',
      body: JSON.stringify({ code: 'authentication.unauthorized', detail: 'revoked' })
    });
  });

  let submitted: unknown = null;
  await page.route('**/furion/furion-identity/profile/password', async (route) => {
    submitted = JSON.parse(route.request().postData() ?? '{}');
    revoked = true;
    await route.fulfill({ status: 204 });
  });

  // 账户页无远端数据，等外壳与页头就绪即可操作表单。
  await openConsole(page, 'zh-CN/account/');

  await currentPassword(page).fill('Valid1!Password');
  await newPassword(page).fill('Another1!Password');
  await confirmPassword(page).fill('Another1!Password');
  await page.getByRole('button', { name: '修改口令' }).click();

  await expect(page).toHaveURL(/\/login\//);
  await expect(page.getByText('口令已修改，请用新口令重新登录。')).toBeVisible();
  expect(submitted).toEqual({ currentPassword: 'Valid1!Password', newPassword: 'Another1!Password' });
});

test('当前口令不正确时留在本页并提示', async ({ page }) => {
  await mockConsole(page);

  await page.route('**/furion/furion-identity/profile/password', (route) =>
    route.fulfill({
      status: 403,
      contentType: 'application/problem+json',
      body: JSON.stringify({ code: 'furion-identity.user.current_password_incorrect', detail: 'wrong' })
    })
  );

  await openConsole(page, 'zh-CN/account/');

  await currentPassword(page).fill('Wrong1!Password');
  await newPassword(page).fill('Another1!Password');
  await confirmPassword(page).fill('Another1!Password');
  await page.getByRole('button', { name: '修改口令' }).click();

  await expect(page.getByText('当前口令不正确，口令未改动。')).toBeVisible();
  await expect(page).toHaveURL(/\/account\//);
});
