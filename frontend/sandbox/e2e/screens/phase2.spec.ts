import fs from 'node:fs';
import path from 'node:path';
import { expect, test } from '@playwright/test';
import { mockConsole } from '../support/fixtures';

/** 阶段 2 代表页截图输出目录，位于仓库根的本地工作记录目录。 */
const OUTPUT_ROOT = path.resolve(process.cwd(), '../../.frontend-refactor/screenshots/phase2');

/** 代表页、地址与“数据已到达”的接口片段。 */
const PAGES = [
  { name: 'overview', url: 'zh-CN/overview/', en: 'en/overview/', api: '/furion/health' },
  { name: 'plugin-detail', url: 'zh-CN/plugins/?view=detail&id=demo', en: 'en/plugins/?view=detail&id=demo', api: '/furion/plugins/demo' },
  { name: 'plugins-attention', url: 'zh-CN/plugins/?view=attention', en: 'en/plugins/?view=attention', api: '/furion/plugins/pending-restarts' }
] as const;

/** 截图的主题、宽度与语言组合。 */
const VARIANTS = [
  { locale: 'zh', theme: 'light', width: 1440, height: 900, suffix: 'zh-light-1440' },
  { locale: 'zh', theme: 'dark', width: 1440, height: 900, suffix: 'zh-dark-1440' },
  { locale: 'en', theme: 'light', width: 1440, height: 900, suffix: 'en-light-1440' },
  { locale: 'zh', theme: 'light', width: 390, height: 844, suffix: 'zh-light-390' }
] as const;

/**
 * 截图阶段 2 代表页
 *
 * 只产出视觉证据，不参与门禁；等待关键接口返回后再截图，避免截到加载态。
 */
test('capture phase-2 representative pages', async ({ browser }) => {
  for (const variant of VARIANTS) {
    const context = await browser.newContext({
      viewport: { width: variant.width, height: variant.height },
      colorScheme: variant.theme === 'dark' ? 'dark' : 'light',
      deviceScaleFactor: 1,
      locale: variant.locale === 'zh' ? 'zh-CN' : 'en'
    });
    for (const target of PAGES) {
      const page = await context.newPage();
      await mockConsole(page);
      await page.addInitScript((payload) => {
        window.localStorage.setItem('furion.sandbox.theme', payload.theme);
        window.localStorage.setItem('furion.sandbox.locale', payload.locale === 'zh' ? 'zh-CN' : 'en');
      }, { theme: variant.theme, locale: variant.locale });
      const ready = page.waitForResponse((response) => response.url().includes(target.api));
      await page.goto(variant.locale === 'zh' ? target.url : target.en, { waitUntil: 'domcontentloaded' });
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
      await ready;
      await page.waitForTimeout(250);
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
  expect(fs.existsSync(OUTPUT_ROOT)).toBe(true);
});
