import fs from 'node:fs';
import path from 'node:path';
import { expect, test } from '@playwright/test';
import { mockConsole } from '../support/fixtures';

/** 截图输出根目录 */
const OUTPUT_ROOT = path.resolve(process.cwd(), '../../.frontend-refactor/screenshots');

/** 页面名、地址、登录态与就绪判据 */
const PAGES = [
  { name: 'login', url: 'zh-CN/login/', authenticated: false, ready: 'form' },
  { name: 'overview', url: 'zh-CN/overview/', authenticated: true, ready: 'heading' },
  { name: 'plugins-list', url: 'zh-CN/plugins/', authenticated: true, ready: 'heading' },
  { name: 'plugins-audits', url: 'zh-CN/plugins/?view=audits', authenticated: true, ready: 'heading' },
  { name: 'plugin-detail', url: 'zh-CN/plugins/?view=detail&id=demo', authenticated: true, ready: 'heading' },
  { name: 'plugins-install', url: 'zh-CN/plugins/?view=install', authenticated: true, ready: 'heading' },
  { name: 'plugins-trusted-authors', url: 'zh-CN/plugins/?view=trusted-authors', authenticated: true, ready: 'heading' },
  { name: 'plugins-attention', url: 'zh-CN/plugins/?view=attention', authenticated: true, ready: 'heading' },
  { name: 'runtime-host', url: 'zh-CN/runtime/?view=host', authenticated: true, ready: 'heading' },
  { name: 'runtime-config', url: 'zh-CN/runtime/?view=config&section=Furion', authenticated: true, ready: 'heading' },
  { name: 'observe-events', url: 'zh-CN/observe/', authenticated: true, ready: 'heading' },
  { name: 'observe-logs', url: 'zh-CN/observe/?view=logs', authenticated: true, ready: 'heading' },
  { name: 'observe-metrics', url: 'zh-CN/observe/?view=metrics', authenticated: true, ready: 'heading' },
  { name: 'account', url: 'zh-CN/account/', authenticated: true, ready: 'heading' },
  { name: 'about', url: 'zh-CN/about/', authenticated: true, ready: 'heading' }
] as const;

/** 主题与宽度组合 */
const VARIANTS = [
  { mode: 'system', width: 1440, height: 900, suffix: 'light-1440' },
  { mode: 'dark', width: 1440, height: 900, suffix: 'dark-1440' },
  { mode: 'system', width: 1024, height: 768, suffix: 'light-1024' },
  { mode: 'system', width: 390, height: 844, suffix: 'light-390' }
] as const;

/** 等页面到达可截图状态 */
async function waitReady(page: import('@playwright/test').Page, ready: 'form' | 'heading'): Promise<void> {
  if (ready === 'form') {
    await expect(page.getByRole('textbox').first()).toBeVisible();
    return;
  }
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
}

test('capture representative console screenshots', async ({ browser }) => {
  for (const variant of VARIANTS) {
    const context = await browser.newContext({
      viewport: { width: variant.width, height: variant.height },
      colorScheme: variant.mode === 'dark' ? 'dark' : 'light',
      deviceScaleFactor: 1,
      locale: 'zh-CN'
    });
    for (const target of PAGES) {
      const page = await context.newPage();
      await mockConsole(page, { authenticated: target.authenticated });
      await page.addInitScript((theme) => {
        window.localStorage.setItem('furion.sandbox.theme', theme);
        window.localStorage.setItem('furion.sandbox.locale', 'zh-CN');
      }, variant.mode);
      await page.goto(target.url);
      await waitReady(page, target.ready);
      await page.waitForTimeout(600);
      const directory = path.join(OUTPUT_ROOT, target.name);
      fs.mkdirSync(directory, { recursive: true });
      await page.screenshot({
        path: path.join(directory, variant.suffix + '.png'),
        fullPage: true,
        animations: 'disabled'
      });
      await page.close();
    }
    await context.close();
  }

  // 事件负载对话框截图，找不到入口按钮就跳过
  const dialogContext = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'zh-CN' });
  const dialogPage = await dialogContext.newPage();
  await mockConsole(dialogPage);
  await dialogPage.goto('zh-CN/observe/', { waitUntil: 'domcontentloaded' });
  const triggers = dialogPage.getByRole('button', { name: /详情|查看|展开/ });
  if (await triggers.count() > 0) {
    await triggers.first().click();
    const dialog = dialogPage.getByRole('dialog');
    if (await dialog.isVisible()) {
      const dialogDirectory = path.join(OUTPUT_ROOT, 'dialogs');
      fs.mkdirSync(dialogDirectory, { recursive: true });
      await dialogPage.waitForTimeout(300);
      await dialogPage.screenshot({ path: path.join(dialogDirectory, 'event-payload-light-1440.png'), animations: 'disabled' });
    }
  }
  await dialogContext.close();
  expect(fs.existsSync(OUTPUT_ROOT)).toBe(true);
});
