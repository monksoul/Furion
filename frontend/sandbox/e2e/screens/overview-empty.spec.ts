import fs from 'node:fs';
import path from 'node:path';
import { expect, test } from '@playwright/test';
import { mockConsole } from '../support/fixtures';

const OUTPUT_ROOT = path.resolve(process.cwd(), '../../.frontend-refactor/screenshots/overview-empty');

test('capture overview with empty attention', async ({ browser }) => {
  for (const viewport of [
    { width: 1440, height: 900, suffix: 'light-1440' },
    { width: 390, height: 844, suffix: 'light-390' },
  ]) {
    const context = await browser.newContext({
      viewport: { width: viewport.width, height: viewport.height },
      locale: 'zh-CN',
    });
    const page = await context.newPage();
    await mockConsole(page);
    for (const endpoint of [
      '/furion/plugins/pending-restarts',
      '/furion/plugins/pending-cleanup',
      '/furion/plugins/cleanup-dead-letters',
      '/furion/plugins/residue',
    ]) {
      await page.route(endpoint, (route) =>
        route.fulfill({ status: 200, contentType: 'application/json', body: '[]' }),
      );
    }
    await page.route('**/furion/health/plugins', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ items: [] }),
      }),
    );
    await page.goto('zh-CN/overview/', { waitUntil: 'domcontentloaded' });
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await expect(page.getByText('没有待处理项')).toBeVisible();
    fs.mkdirSync(OUTPUT_ROOT, { recursive: true });
    await page.screenshot({
      path: path.join(OUTPUT_ROOT, viewport.suffix + '.png'),
      fullPage: true,
      animations: 'disabled',
    });
    await context.close();
  }
  expect(fs.existsSync(OUTPUT_ROOT)).toBe(true);
});
