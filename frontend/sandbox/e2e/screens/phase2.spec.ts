import fs from 'node:fs';
import path from 'node:path';
import { expect, test } from '@playwright/test';
import { mockConsole } from '../support/fixtures';

const OUTPUT_ROOT = path.resolve(process.cwd(), '../../.frontend-refactor/screenshots/phase2');

const PAGES = [
  { name: 'overview', url: 'zh-CN/overview/', en: 'en/overview/', api: '/furion/health', scrollable: true },
  { name: 'plugins-list', url: 'zh-CN/plugins/', en: 'en/plugins/', api: '/furion/plugins', scrollable: false },
  {
    name: 'plugin-detail',
    url: 'zh-CN/plugins/?view=detail&id=demo',
    en: 'en/plugins/?view=detail&id=demo',
    api: '/furion/plugins/demo',
    scrollable: true,
  },
  {
    name: 'plugins-attention',
    url: 'zh-CN/plugins/?view=attention',
    en: 'en/plugins/?view=attention',
    api: '/furion/plugins/pending-restarts',
    scrollable: false,
  },
  {
    name: 'runtime-host',
    url: 'zh-CN/runtime/?view=host',
    en: 'en/runtime/?view=host',
    api: '/furion/health',
    scrollable: false,
  },
  {
    name: 'runtime-config',
    url: 'zh-CN/runtime/?view=config',
    en: 'en/runtime/?view=config',
    api: '/furion/settings',
    scrollable: false,
  },
] as const;

const VARIANTS = [
  { locale: 'zh', theme: 'light', width: 1440, height: 900, suffix: 'zh-light-1440' },
  { locale: 'zh', theme: 'dark', width: 1440, height: 900, suffix: 'zh-dark-1440' },
  { locale: 'en', theme: 'light', width: 1440, height: 900, suffix: 'en-light-1440' },
  { locale: 'zh', theme: 'light', width: 768, height: 1024, suffix: 'zh-light-768' },
  { locale: 'zh', theme: 'light', width: 390, height: 844, suffix: 'zh-light-390' },
] as const;

test('capture phase-2 representative pages', async ({ browser }) => {
  for (const variant of VARIANTS) {
    const context = await browser.newContext({
      viewport: { width: variant.width, height: variant.height },
      colorScheme: variant.theme === 'dark' ? 'dark' : 'light',
      deviceScaleFactor: 1,
      locale: variant.locale === 'zh' ? 'zh-CN' : 'en',
    });
    for (const target of PAGES) {
      const page = await context.newPage();
      await mockConsole(page);
      await page.addInitScript(
        (payload) => {
          window.localStorage.setItem('furion.sandbox.theme', payload.theme);
          window.localStorage.setItem('furion.sandbox.locale', payload.locale === 'zh' ? 'zh-CN' : 'en');
        },
        { theme: variant.theme, locale: variant.locale },
      );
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
        animations: 'disabled',
      });
      if (target.scrollable) {
        await page.evaluate(() => {
          const candidates = Array.from(document.querySelectorAll<HTMLElement>('*'));
          const scroller = candidates.find((node) => {
            const style = getComputedStyle(node);
            const canScroll = style.overflowY === 'auto' || style.overflowY === 'scroll';
            return canScroll && node.scrollHeight > node.clientHeight + 40;
          });
          if (scroller !== undefined) scroller.scrollTop = scroller.scrollHeight;
        });
        await page.waitForTimeout(200);
        await page.screenshot({
          path: path.join(directory, variant.suffix + '-bottom.png'),
          fullPage: true,
          animations: 'disabled',
        });
      }
      await page.close();
    }
    await context.close();
  }
  expect(fs.existsSync(OUTPUT_ROOT)).toBe(true);
});
