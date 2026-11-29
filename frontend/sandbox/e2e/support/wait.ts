import { expect, type Locator, type Page, type Response } from '@playwright/test';

/**
 * 控制台 e2e 等待助手
 *
 * mock e2e 的稳定性统一靠“显式等待”而不是时长猜测：
 * - 会话恢复与外壳渲染：waitForConsoleShell / waitForConsoleReady / openConsole；
 * - 数据装载：waitForApi（等关键接口响应）或 waitForContent（等页面内容标记）；
 * - 主题偏好：waitForTheme。
 * 用例里不再使用 page.waitForTimeout 与 waitUntil:'networkidle'。
 */

/** 就绪等待默认上限；与 playwright.config.ts 的 expect.timeout 一致，冷启动慢的用例可显式放宽。 */
export const READY_TIMEOUT = 15_000;

/**
 * 认证外壳的就绪标记
 *
 * Astryx AppShell 渲染的「跳至内容」链接（锚点即主内容区）只会在认证外壳里出现；
 * 会话恢复期间外壳返回的是 BootSurface，没有这个链接。
 * 用锚点而非按钮文案，避免依赖语言与视口（窄屏一级导航收进抽屉，导航链接不可见）。
 */
const SHELL_MARKER = 'a[href="#astryx-app-shell-main"]';

/** 控制台就绪等待选项。 */
export interface ConsoleReadyOptions {
  /** 显式等待根主题属性，例如主题持久化用例的 'dark'。 */
  theme?: 'light' | 'dark';
  /** 放宽等待上限，默认 {@link READY_TIMEOUT}。 */
  timeout?: number;
}

/**
 * 等待控制台外壳就绪（会话恢复完成 + AppShell 渲染）
 *
 * 不等待 h1：无权限视图只渲染 Banner，没有页头，但同样要求外壳已就绪。
 *
 * @param page 页面
 * @param options 主题与超时
 */
export async function waitForConsoleShell(page: Page, options: ConsoleReadyOptions = {}): Promise<void> {
  const timeout = options.timeout ?? READY_TIMEOUT;
  if (options.theme !== undefined) {
    await waitForTheme(page, options.theme, timeout);
  }
  await expect(page.locator(SHELL_MARKER).first(), '控制台外壳未渲染（会话恢复未完成）').toBeVisible({ timeout });
}

/**
 * 等待工作区页面就绪：外壳就绪 + 页头 h1 可见
 *
 * @param page 页面
 * @param options 主题与超时
 */
export async function waitForConsoleReady(page: Page, options: ConsoleReadyOptions = {}): Promise<void> {
  await waitForConsoleShell(page, options);
  await expect(page.locator('h1').first(), '工作区页头 h1 未渲染').toBeVisible({
    timeout: options.timeout ?? READY_TIMEOUT
  });
}

/**
 * 打开控制台路由并等待页面就绪
 *
 * 导航只等到 domcontentloaded（静态导出首屏），剩余就绪全部交给显式断言。
 *
 * @param page 页面
 * @param path 相对 baseURL 的路径，例如 `zh-CN/plugins/`
 * @param options 主题与超时；`shellOnly` 为 true 时只等外壳（无权限视图没有 h1）
 * @returns 导航响应，便于断言 404 等状态码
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
 * 等待关键接口响应，替代 waitUntil:'networkidle'
 *
 * 必须在触发导航或动作之前调用（先挂等待，再跳转/点击），否则可能错过响应。
 *
 * @param page 页面
 * @param match 响应 URL 匹配函数
 * @param timeout 等待上限，默认 {@link READY_TIMEOUT}
 * @returns 命中的响应
 */
export function waitForApi(
  page: Page,
  match: (url: URL) => boolean,
  timeout: number = READY_TIMEOUT
): Promise<Response> {
  return page.waitForResponse((response) => match(new URL(response.url())), { timeout });
}

/**
 * 等待内容标记出现
 *
 * 由用例给出“数据已到达”的页面内容（mock 数据里的固定文案），
 * 比等待 networkidle 更精确，也不会把后台轮询算进等待。
 *
 * @param markers 内容定位器；每个都必须可见
 * @param timeout 等待上限，默认 {@link READY_TIMEOUT}
 */
export async function waitForContent(markers: Locator[], timeout: number = READY_TIMEOUT): Promise<void> {
  for (const marker of markers) {
    await expect(marker.first()).toBeVisible({ timeout });
  }
}

/**
 * 等待根主题属性生效
 *
 * 首屏主题由内联脚本在样式表生效前写入根属性；偏好切换也写同一个属性。
 *
 * @param page 页面
 * @param theme 期望主题
 * @param timeout 等待上限，默认 {@link READY_TIMEOUT}
 */
export async function waitForTheme(page: Page, theme: 'light' | 'dark', timeout: number = READY_TIMEOUT): Promise<void> {
  await expect(page.locator('html'), '根属性 data-theme 未变成 ' + theme).toHaveAttribute('data-theme', theme, { timeout });
}

/**
 * 断言当前页面没有页面级横向溢出
 *
 * 在用例完成“数据已出现”的等待之后调用，量到的是最终布局。
 *
 * @param page 页面
 * @param label 失败信息里用于定位的页面/宽度描述
 */
export async function expectNoHorizontalOverflow(page: Page, label: string): Promise<void> {
  const dimensions = await page.evaluate(() => ({
    width: window.innerWidth,
    scrollWidth: document.documentElement.scrollWidth
  }));
  expect(dimensions.scrollWidth, label + ' 出现页面级横向溢出：' + JSON.stringify(dimensions)).toBeLessThanOrEqual(dimensions.width);
}
