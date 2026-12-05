import { expect, test, type Locator, type Page } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { expectNoHorizontalOverflow, openConsole, waitForContent } from './support/wait';

const PAGES = ['overview', 'plugins', 'runtime', 'observe', 'account', 'about'] as const;

const PAGE_CONTENT: Record<(typeof PAGES)[number], (page: Page) => Locator> = {
  overview: (page) => page.getByText('示例事件'),
  plugins: (page) => page.getByText('Demo', { exact: true }),
  runtime: (page) => page.getByText(/总耗时/),
  observe: (page) => page.getByText('示例事件'),
  account: (page) => page.getByRole('heading', { name: 'Furion Admin' }),
  about: (page) => page.getByText('6.0.0', { exact: true }),
};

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

test('宽屏下页面标题与内容左边缘对齐', async ({ page }) => {
  await page.setViewportSize({ width: 2016, height: 900 });
  await mockConsole(page);
  await openConsole(page, 'zh-CN/overview/');
  const title = page.getByRole('heading', { level: 1, name: '总览' });
  const section = page.getByRole('heading', { level: 2, name: '系统状态' });
  await waitForContent([title, section]);
  const titleBox = await title.boundingBox();
  const sectionBox = await section.boundingBox();
  expect(titleBox).not.toBeNull();
  expect(sectionBox).not.toBeNull();
  expect(Math.abs((titleBox?.x ?? 0) - (sectionBox?.x ?? 0))).toBeLessThanOrEqual(1);
});

test('宽屏下插件页标题与左侧面板左边缘对齐', async ({ page }) => {
  await page.setViewportSize({ width: 2016, height: 900 });
  await mockConsole(page);
  await openConsole(page, 'zh-CN/plugins/');
  const title = page.getByRole('heading', { level: 1, name: '插件' });
  const panel = page.getByRole('complementary');
  await waitForContent([title, panel]);
  const titleBox = await title.boundingBox();
  const panelBox = await panel.boundingBox();
  const panelPadding = await panel.evaluate((element) => Number.parseFloat(getComputedStyle(element).paddingLeft));
  expect(titleBox).not.toBeNull();
  expect(panelBox).not.toBeNull();
  expect(Math.abs((titleBox?.x ?? 0) - ((panelBox?.x ?? 0) + panelPadding))).toBeLessThanOrEqual(1);
});

const longEvent = {
  timestampUtc: '2026-01-02T03:04:05Z',
  pluginId: 'furion-identity',
  targetPluginId: null,
  eventType: 'Furion.Plugins.Registry.Events.FurionPluginUnloadResidueDiagnosedEvent',
  level: 'warning',
  message:
    'FurionPluginUnloadResidueDiagnosedEventWithAnExtremelyLongUnbrokenMessageThatMustNotPushThePageWiderThanTheViewport',
  data: null,
};

function longEventMarker(page: Page): Locator {
  return page.getByText(/FurionPluginUnloadResidueDiagnosedEvent/);
}

test('总览的长事件文本不能撑宽页面', async ({ page }) => {
  await mockConsole(page);
  await page.route('**/furion/observability/events**', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        items: Array.from({ length: 6 }, () => longEvent),
        total: 6,
        page: 1,
        pageSize: 20,
        plugins: ['furion-identity'],
        captureEnabled: true,
      }),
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
      body: JSON.stringify({
        items: Array.from({ length: 20 }, () => longEvent),
        total: 20,
        page: 1,
        pageSize: 20,
        plugins: ['furion-identity'],
        captureEnabled: true,
      }),
    });
  });
  for (const width of [320, 768, 1024, 1280, 1440, 1717]) {
    await page.setViewportSize({ width, height: 900 });
    await openConsole(page, 'zh-CN/observe/');
    await waitForContent([longEventMarker(page)]);
    await expectNoHorizontalOverflow(page, 'observe 长事件 at ' + width + 'px');
  }
});
