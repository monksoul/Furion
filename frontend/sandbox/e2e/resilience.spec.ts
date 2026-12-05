import { expect, test } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole } from './support/wait';

test('插件列表请求失败时显示可重试错误，重试成功后恢复列表', async ({ page }) => {
  await mockConsole(page);
  let failing = true;
  await page.route(
    (url) => url.pathname === '/furion/plugins',
    async (route) => {
      if (failing) {
        await route.fulfill({
          status: 503,
          contentType: 'application/json',
          body: JSON.stringify({ code: 'test.unavailable', message: 'temporary failure' }),
        });
        return;
      }

      await route.fallback();
    },
  );

  await openConsole(page, 'zh-CN/plugins/');
  const retry = page.getByRole('button', { name: '重试' }).first();
  await expect(retry).toBeVisible({ timeout: 15_000 });

  failing = false;
  await retry.click({ timeout: 5_000 }).catch(() => undefined);
  await expect(page.getByText('Demo', { exact: true }).first()).toBeVisible();
});
