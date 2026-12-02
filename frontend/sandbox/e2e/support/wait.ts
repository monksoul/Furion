import { expect, type Locator, type Page, type Response } from '@playwright/test';

/** 控制台 e2e 显式等待助手 */

/** 就绪等待默认上限，与 playwright.config.ts 的 expect.timeout 相同 */
export const READY_TIMEOUT = 15_000;

/**
 * 认证外壳的就绪标记
 *
 * AppShell 的「跳至内容」链接只在认证外壳里出现，会话恢复期间没有
 */
const SHELL_MARKER = 'a[href="#astryx-app-shell-main"]';

export interface ConsoleReadyOptions {
  /** 期望的主题，例如 'dark' */
  theme?: 'light' | 'dark';
  /** 等待上限，默认 {@link READY_TIMEOUT} */
  timeout?: number;
}

/**
 * 等待控制台外壳出现
 *
 * 只等外壳，不等 h1；无权限视图只有 Banner，没有页头
 */
export async function waitForConsoleShell(page: Page, options: ConsoleReadyOptions = {}): Promise<void> {
  const timeout = options.timeout ?? READY_TIMEOUT;
  if (options.theme !== undefined) {
    await waitForTheme(page, options.theme, timeout);
  }
  await expect(page.locator(SHELL_MARKER).first(), '控制台外壳未渲染（会话恢复未完成）').toBeVisible({ timeout });
}

/** 等待工作区页面就绪：外壳出现且页头 h1 可见 */
export async function waitForConsoleReady(page: Page, options: ConsoleReadyOptions = {}): Promise<void> {
  await waitForConsoleShell(page, options);
  await expect(page.locator('h1').first(), '工作区页头 h1 未渲染').toBeVisible({
    timeout: options.timeout ?? READY_TIMEOUT
  });
}

/**
 * 打开控制台路由并等待页面就绪
 *
 * 导航只等到 domcontentloaded，剩余就绪交给显式断言
 *
 * @param path 相对 baseURL 的路径
 * @param options `shellOnly` 只等外壳
 */
export async function openConsole(
  page: Page,
  path: string,
  options: ConsoleReadyOptions & { shellOnly?: boolean } = {}
): Promise<Response | null> {
  const response = await page.goto(path, { waitUntil: 'domcontentloaded' });
  if (options.shellOnly === true) {
    await waitForConsoleShell(page, options);
  } else {
    await waitForConsoleReady(page, options);
  }
  return response;
}

/**
 * 等待关键接口响应
 *
 * 先调用本函数再导航或点击，顺序反过来会错过响应
 *
 * @param match 响应 URL 匹配函数
 * @param timeout 等待上限，默认 READY_TIMEOUT
 */
export function waitForApi(
  page: Page,
  match: (url: URL) => boolean,
  timeout: number = READY_TIMEOUT
): Promise<Response> {
  return page.waitForResponse((response) => match(new URL(response.url())), { timeout });
}

/**
 * 等待内容标记出现，每个定位器都可见才算就绪
 *
 * @param markers 内容定位器
 * @param timeout 等待上限，默认 {@link READY_TIMEOUT}
 */
export async function waitForContent(markers: Locator[], timeout: number = READY_TIMEOUT): Promise<void> {
  for (const marker of markers) {
    await expect(marker.first()).toBeVisible({ timeout });
  }
}

/** 等待根属性 data-theme 变成指定主题 */
export async function waitForTheme(page: Page, theme: 'light' | 'dark', timeout: number = READY_TIMEOUT): Promise<void> {
  await expect(page.locator('html'), '根属性 data-theme 未变成 ' + theme).toHaveAttribute('data-theme', theme, { timeout });
}

/**
 * 断言页面没有页面级横向溢出
 *
 * @param label 失败信息里的页面与宽度描述
 */
export async function expectNoHorizontalOverflow(page: Page, label: string): Promise<void> {
  const dimensions = await page.evaluate(() => ({
    width: window.innerWidth,
    scrollWidth: document.documentElement.scrollWidth
  }));
  expect(dimensions.scrollWidth, label + ' 出现页面级横向溢出：' + JSON.stringify(dimensions)).toBeLessThanOrEqual(dimensions.width);
}
