import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Locator, type Page } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole, waitForConsoleShell, waitForContent } from './support/wait';

const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22a', 'wcag22aa'];

test.setTimeout(180_000);

async function expectNoBlockingViolations(page: Page, label: string): Promise<void> {
  const result = await new AxeBuilder({ page }).withTags(tags).analyze();
  const blocking = result.violations.filter(
    (violation) => violation.impact === 'critical' || violation.impact === 'serious',
  );
  expect(
    blocking,
    label + ' 可访问性违规：' + blocking.map((item) => item.id + ':' + item.nodes.length).join(','),
  ).toEqual([]);
}

const consoleViews = [
  'zh-CN/overview/',
  'zh-CN/plugins/',
  'zh-CN/plugins/?view=detail&id=demo',
  'zh-CN/plugins/?view=install',
  'zh-CN/plugins/?view=upgrade&id=demo',
  'zh-CN/plugins/?view=trusted-authors',
  'zh-CN/plugins/?view=attention',
  'zh-CN/apps/',
  'zh-CN/runtime/',
  'zh-CN/runtime/?view=config',
  'zh-CN/runtime/?view=scripts',
  'zh-CN/observe/',
  'zh-CN/observe/?view=logs',
  'zh-CN/observe/?view=discovery',
  'zh-CN/observe/?view=metrics',
  'zh-CN/observe/?view=watchdog',
  'zh-CN/account/',
  'zh-CN/about/',
];

test('登录页无 critical/serious 可访问性问题', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  for (const entry of ['zh-CN/login/', 'en/login/']) {
    await page.goto(entry, { waitUntil: 'domcontentloaded' });
    await expect(page.getByRole('heading', { name: /登录控制台|Sign in to the console/ })).toBeVisible();
    await expectNoBlockingViolations(page, entry);
  }
});

test('控制台全部视图无 critical/serious 可访问性问题', async ({ page }) => {
  await mockConsole(page);
  for (const entry of consoleViews) {
    await openConsole(page, entry);
    await expectNoBlockingViolations(page, entry);
  }

  await openConsole(page, 'en/overview/');
  await expectNoBlockingViolations(page, 'en/overview/');
});

test('覆盖层无 critical/serious 可访问性问题', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/overview/');

  await page.keyboard.press('Control+k');
  await expect(page.getByRole('dialog')).toBeVisible();
  await expectNoBlockingViolations(page, 'command-palette');
  await page.keyboard.press('Escape');

  await page
    .getByRole('button', { name: /任务|Tasks/ })
    .first()
    .click();
  await expect(page.getByRole('dialog')).toBeVisible();
  await expectNoBlockingViolations(page, 'task-tray');
  await page.keyboard.press('Escape');

  await page
    .getByRole('button', { name: /待处理|Attention/ })
    .first()
    .click();
  await expect(page.getByRole('dialog')).toBeVisible();
  await expectNoBlockingViolations(page, 'attention-drawer');
  await page.keyboard.press('Escape');

  await page.keyboard.press('?');
  await expect(page.getByRole('dialog')).toBeVisible();
  await expectNoBlockingViolations(page, 'shortcuts-dialog');
});

test('错误页无 critical/serious 可访问性问题', async ({ page }) => {
  await mockConsole(page, { permissions: [] });
  await page.goto('zh-CN/plugins/', { waitUntil: 'domcontentloaded' });
  await waitForConsoleShell(page);
  await expect(page.getByText('无权访问', { exact: true })).toBeVisible();
  await expectNoBlockingViolations(page, 'forbidden-inline');

  const response = await page.goto('zh-CN/unknown-route/', { waitUntil: 'domcontentloaded' });
  expect(response?.status()).toBe(404);
  await expect(page.locator('h1').first()).toBeVisible();
  await expectNoBlockingViolations(page, 'not-found-404');
});

test('深色模式与移动端无 critical/serious 可访问性问题', async ({ page }) => {
  await mockConsole(page);
  await page.addInitScript(() => window.localStorage.setItem('furion.sandbox.theme', 'dark'));
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.setViewportSize({ width: 390, height: 844 });

  const views: Array<{ path: string; markers: (page: Page) => Locator[] }> = [
    { path: 'zh-CN/overview/', markers: (page) => [page.getByText('示例事件')] },
    { path: 'zh-CN/plugins/?view=detail&id=demo', markers: (page) => [page.getByText('示例插件')] },
    { path: 'zh-CN/observe/?view=logs', markers: (page) => [page.getByText('示例日志')] },
    { path: 'zh-CN/runtime/?view=config', markers: (page) => [page.getByText('Furion:PluginHost:InstallDirectory')] },
    { path: 'zh-CN/account/', markers: (page) => [page.getByRole('heading', { name: 'Furion Admin' })] },
  ];
  for (const view of views) {
    await openConsole(page, view.path, { theme: 'dark' });
    await waitForContent(view.markers(page));
    await expectNoBlockingViolations(page, 'dark-mobile:' + view.path);
  }
});
