import { expect, type Locator, type Page, type Response } from '@playwright/test';

export const READY_TIMEOUT = 15_000;

const SHELL_MARKER = 'a[href="#astryx-app-shell-main"]';

export interface ConsoleReadyOptions {
  theme?: 'light' | 'dark';
  timeout?: number;
}

export async function waitForConsoleShell(page: Page, options: ConsoleReadyOptions = {}): Promise<void> {
  const timeout = options.timeout ?? READY_TIMEOUT;
  if (options.theme !== undefined) {
    await waitForTheme(page, options.theme, timeout);
  }
  await expect(page.locator(SHELL_MARKER).first(), '控制台外壳未渲染（会话恢复未完成）').toBeVisible({ timeout });
}

export async function waitForConsoleReady(page: Page, options: ConsoleReadyOptions = {}): Promise<void> {
  await waitForConsoleShell(page, options);
  await expect(page.locator('h1').first(), '工作区页头 h1 未渲染').toBeVisible({
    timeout: options.timeout ?? READY_TIMEOUT,
  });
}

export async function openConsole(
  page: Page,
  path: string,
  options: ConsoleReadyOptions & { shellOnly?: boolean } = {},
): Promise<Response | null> {
  const response = await page.goto(path, { waitUntil: 'domcontentloaded' });
  if (options.shellOnly === true) {
    await waitForConsoleShell(page, options);
  } else {
    await waitForConsoleReady(page, options);
  }
  return response;
}

export function waitForApi(
  page: Page,
  match: (url: URL) => boolean,
  timeout: number = READY_TIMEOUT,
): Promise<Response> {
  return page.waitForResponse((response) => match(new URL(response.url())), { timeout });
}

export async function waitForContent(markers: Locator[], timeout: number = READY_TIMEOUT): Promise<void> {
  for (const marker of markers) {
    await expect(marker.first()).toBeVisible({ timeout });
  }
}

export async function waitForTheme(
  page: Page,
  theme: 'light' | 'dark',
  timeout: number = READY_TIMEOUT,
): Promise<void> {
  await expect(page.locator('html'), '根属性 data-theme 未变成 ' + theme).toHaveAttribute('data-theme', theme, {
    timeout,
  });
}

export async function expectNoHorizontalOverflow(page: Page, label: string): Promise<void> {
  const dimensions = await page.evaluate(() => ({
    width: window.innerWidth,
    scrollWidth: document.documentElement.scrollWidth,
  }));
  expect(dimensions.scrollWidth, label + ' 出现页面级横向溢出：' + JSON.stringify(dimensions)).toBeLessThanOrEqual(
    dimensions.width,
  );
}
