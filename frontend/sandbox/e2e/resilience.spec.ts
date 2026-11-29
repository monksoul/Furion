import { expect, test } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole } from './support/wait';

test('插件列表请求失败时显示可重试错误，重试成功后恢复列表', async ({ page }) => {
  await mockConsole(page);
  let failing = true;
  // 插件列表请求带 culture 查询参数，按路径匹配避免漏掉查询串。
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

  // 页头 h1 由外壳渲染，失败态整页依旧可用；错误与重试由列表区显式等待。
  await openConsole(page, 'zh-CN/plugins/');
  const retry = page.getByRole('button', { name: '重试' }).first();
  // 静态导出的首屏脚本较大，冷启动时把等待放宽，避免把环境慢当成功能失败。
  await expect(retry).toBeVisible({ timeout: 15_000 });

  failing = false;
  // SWR 自带的指数退避重试可能与手动点击同时生效：按钮被成功列表替换后点不到不算失败，
  // 最终以列表恢复为唯一断言。
  await retry.click({ timeout: 5_000 }).catch(() => undefined);
  await expect(page.getByText('Demo', { exact: true }).first()).toBeVisible();
});
