import { test, type Locator, type Page } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { expectNoHorizontalOverflow, openConsole, waitForContent } from './support/wait';

const PAGES = ['overview', 'plugins', 'runtime', 'observe', 'account', 'about'] as const;

/**
 * 各页面「数据已到」的内容标记
 *
 * 横向溢出必须按最终内容度量：等 mock 数据渲染出来再量，代替以前等 networkidle。
 */
const PAGE_CONTENT: Record<(typeof PAGES)[number], (page: Page) => Locator> = {
  overview: (page) => page.getByText('示例事件'),
  plugins: (page) => page.getByText('Demo', { exact: true }),
  runtime: (page) => page.getByText(/总耗时/),
  observe: (page) => page.getByText('示例事件'),
  account: (page) => page.getByRole('heading', { name: 'Furion Admin' }),
  about: (page) => page.getByText('6.0.0', { exact: true })
};

// 每个工作区一条独立用例：用例内串行覆盖 6 档宽度，失败时直接定位到页面，且各自有独立超时。
for (const workspace of PAGES) {
  test('控制台页面无页面级横向滚动 · ' + workspace, async ({ page }) => {
    await mockConsole(page);
    for (const width of [320, 768, 1024, 1280, 1440, 1920]) {
      await page.setViewportSize({ width, height: 900 });
      await openConsole(page, 'zh-CN/' + workspace + '/');
      await waitForContent([PAGE_CONTENT[workspace](page)]);
      await expectNoHorizontalOverflow(page, workspace + ' at ' + width + 'px');
    }
  });
}

const longEvent = {
  timestampUtc: '2026-01-02T03:04:05Z',
  pluginId: 'furion-identity',
  targetPluginId: null,
  eventType: 'Furion.Plugins.Registry.Events.FurionPluginUnloadResidueDiagnosedEvent',
  level: 'warning',
  message: 'FurionPluginUnloadResidueDiagnosedEventWithAnExtremelyLongUnbrokenMessageThatMustNotPushThePageWiderThanTheViewport',
  data: null
};

/** 长事件表格数据到达的显式信号（事件类型是未截断的固定文案）。 */
function longEventMarker(page: Page): Locator {
  return page.getByText(/FurionPluginUnloadResidueDiagnosedEvent/);
}

test('总览的长事件文本不能撑宽页面', async ({ page }) => {
  await mockConsole(page);
  await page.route('**/furion/observability/events**', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ items: Array.from({ length: 6 }, () => longEvent), total: 6, page: 1, pageSize: 20, plugins: ['furion-identity'], captureEnabled: true })
    });
  });
  for (const width of [320, 768, 1280, 1440, 1717]) {
    await page.setViewportSize({ width, height: 900 });
    await openConsole(page, 'zh-CN/overview/');
    await waitForContent([longEventMarker(page)]);
    await expectNoHorizontalOverflow(page, 'overview 长事件 at ' + width + 'px');
  }
});

test('观测事件表格的长事件类型不能撑宽页面', async ({ page }) => {
  await mockConsole(page);
  await page.route('**/furion/observability/events**', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ items: Array.from({ length: 20 }, () => longEvent), total: 20, page: 1, pageSize: 20, plugins: ['furion-identity'], captureEnabled: true })
    });
  });
  for (const width of [320, 768, 1024, 1280, 1440, 1717]) {
    await page.setViewportSize({ width, height: 900 });
    await openConsole(page, 'zh-CN/observe/');
    await waitForContent([longEventMarker(page)]);
    await expectNoHorizontalOverflow(page, 'observe 长事件 at ' + width + 'px');
  }
});
