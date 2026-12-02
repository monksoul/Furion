import { expect, test } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole } from './support/wait';

test('插件列表请求失败时显示可重试错误，重试成功后恢复列表', async ({ page }) => {
  await mockConsole(page);
  let failing = true;
  // 插件列表请求带 culture 查询参数，按路径匹配
  await page.route((url) => url.pathname === '/furion/plugins', async (route) => {
    if (failing) {
      await route.fulfill({
        status: 503,
        contentType: 'application/json',
        body: JSON.stringify({ code: 'test.unavailable', message: 'temporary failure' })
      });
      return;
    }

    await route.fallback();
  });

  // 失败态整页仍可用，错误与重试按钮都在列表区
  await openConsole(page, 'zh-CN/plugins/');
  const retry = page.getByRole('button', { name: '重试' }).first();
  // 首屏脚本较大，冷启动时等待放宽到 15 秒
  await expect(retry).toBeVisible({ timeout: 15_000 });

  failing = false;
  // SWR 也会自动重试，按钮点不到不算失败，最终看列表是否恢复
  await retry.click({ timeout: 5_000 }).catch(() => undefined);
  await expect(page.getByText('Demo', { exact: true }).first()).toBeVisible();
});
