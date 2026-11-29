import { test as base, expect, type APIRequestContext, type Page } from '@playwright/test';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

/**
 * 真实宿主 e2e 公共夹具
 *
 * 与 mock e2e 的区别：这里所有数据都来自真实示例宿主，登录、插件生命周期、
 * 配置写入与可观测读的都是宿主真实端点，不做 `page.route` 拦截。
 *
 * 凭据来源按优先级：
 * 1. `FURION_ADMIN_PASSWORD`（以及可选的 `FURION_ADMIN_USER`）
 * 2. `FURION_ADMIN_PASSWORD_FILE` 指向的 `{ "username": ..., "password": ... }` JSON
 * 3. `scripts/real-host-start.mjs` 写出的 `<dataDir>/real-host-state.json` 里的初始管理员凭据文件
 * 4. 默认隔离数据目录 `<tmp>/furion-real-host/data-<port>/furion-identity/initial-admin.json`
 * 5. 仓库内示例宿主数据目录的 `initial-admin.json`（手工 `dotnet run` 且尚未登录时存在）
 *
 * 身份插件只在启动期写出初始管理员凭据文件；首次登录后该文件可能被宿主清理，
 * 因此重复执行请用 FURION_ADMIN_PASSWORD 或重新启动隔离宿主。
 */

/**
 * 从当前工作目录向上查找仓库根（含 backend/samples/Furion.Samples.Host 的目录）。
 * Playwright 以 CommonJS 加载 TS 夹具，不能用 import.meta.url。
 */
function findRepoRoot(): string {
  let directory = process.cwd();
  for (let depth = 0; depth < 8; depth += 1) {
    if (fs.existsSync(path.join(directory, 'backend', 'samples', 'Furion.Samples.Host'))) {
      return directory;
    }
    const parent = path.dirname(directory);
    if (parent === directory) break;
    directory = parent;
  }
  return process.cwd();
}

const repoRoot = findRepoRoot();

const hostPort = process.env.FURION_HOST_PORT ?? '5120';
/** 宿主源地址（无末尾斜杠）。 */
export const hostUrl = (process.env.FURION_HOST_URL ?? `http://127.0.0.1:${hostPort}`).replace(/\/+$/, '');
/** 控制台路由前缀（无末尾斜杠），默认 /furion。 */
export const prefix = normalizePrefix(process.env.FURION_PREFIX ?? '/furion');
/** 宿主管理面绝对地址：宿主源 + 前缀。 */
export const apiBase = hostUrl + prefix;
/** 是否跑在非默认前缀（非 /furion）的宿主上。 */
export const isNonDefaultPrefix = prefix !== '/furion';
/** 认证插件标识。 */
export const authProvider = process.env.FURION_AUTH_PROVIDER ?? 'furion-identity';
/** 安装/生命周期专项使用的样例插件标识。 */
export const testPluginId = process.env.FURION_TEST_PLUGIN_ID ?? 'sample-static-frontend';
/** 受信作者专项使用的 64 位十六进制指纹（仅测试用，非真实作者）。 */
export const testTrustFingerprint = 'A1'.repeat(32);

/** 配置读写专项使用的非敏感配置键与测试值。 */
export const CONFIG_TEST_KEY = 'Logging:LogLevel:Default';
export const CONFIG_TEST_VALUE = 'Debug';

/** 解析安装用例使用的样例 .fpkg；找不到时返回 null，用例据此跳过并说明原因。 */
export function resolveSampleFpkg(): string | null {
  const explicit = process.env.FURION_SAMPLE_FPKG;
  const candidates: string[] = [];
  if (explicit !== undefined && explicit.length > 0) candidates.push(path.resolve(explicit));
  candidates.push(path.join(repoRoot, 'backend', 'samples', 'artifacts', testPluginId + '.fpkg'));
  candidates.push(path.join(os.tmpdir(), 'furion-real-host', testPluginId + '.fpkg'));
  for (const file of candidates) {
    if (fs.existsSync(file)) return file;
  }
  return null;
}

/** 把前缀规范为 `/{segment}` 形式。 */
function normalizePrefix(value: string): string {
  const trimmed = value.trim();
  if (trimmed.length === 0) return '/furion';
  const withLeading = trimmed.startsWith('/') ? trimmed : '/' + trimmed;
  return withLeading.replace(/\/+$/, '') || '/furion';
}

/** 真实宿主启动脚本写出的状态文件路径。 */
function statePath(): string {
  const explicit = process.env.FURION_REAL_HOST_STATE;
  if (explicit !== undefined && explicit.length > 0) return explicit;
  const dataDir = process.env.FURION_REAL_HOST_DATA_DIR
    ?? path.join(os.tmpdir(), 'furion-real-host', `data-${hostPort}`);
  return path.join(dataDir, 'real-host-state.json');
}

interface RealHostState {
  url?: string;
  prefix?: string;
  dataDir?: string;
  initialAdminPath?: string | null;
}

/** 读取启动脚本写出的宿主状态；不存在时返回 null。 */
function readState(): RealHostState | null {
  const file = statePath();
  if (!fs.existsSync(file)) return null;
  try {
    return JSON.parse(fs.readFileSync(file, 'utf8')) as RealHostState;
  } catch {
    return null;
  }
}

const state = readState();

/** 进程内缓存已解析的凭据：身份插件会在首次登录成功后删除 initial-admin.json。 */
let cachedCredentials: { username: string; password: string } | null = null;

/**
 * 当前浏览器可用的刷新令牌
 *
 * 身份插件签发的刷新令牌一次性轮换：每个新 page 都注入同一个旧令牌会拿到 401。
 * 用例串行执行时，从成功启动的控制台页面回读轮换后的新令牌并更新这里，
 * 让后续用例共用同一条真实令牌链；同时也避免每个用例各登录一次触发宿主
 * 登录端点的 10 次/分钟 IP 限流。
 */
let currentRefreshToken: string | null = null;

/** 读取凭据 JSON，字段不完整时返回 null。 */
function readCredentialFile(file: string): { username: string; password: string } | null {
  if (!fs.existsSync(file)) return null;
  try {
    const parsed = JSON.parse(fs.readFileSync(file, 'utf8')) as { username?: unknown; password?: unknown };
    if (typeof parsed.username === 'string' && typeof parsed.password === 'string' && parsed.password.length > 0) {
      return { username: parsed.username, password: parsed.password };
    }
  } catch {
    /* 落到下一个来源 */
  }
  return null;
}

/** 解析真实登录凭据；找不到时给出可执行的修复说明。 */
export function resolveCredentials(): { username: string; password: string } {
  if (cachedCredentials !== null) return cachedCredentials;

  const explicitUser = process.env.FURION_ADMIN_USER;
  const fromEnvPassword = process.env.FURION_ADMIN_PASSWORD;
  if (fromEnvPassword !== undefined && fromEnvPassword.length > 0) {
    cachedCredentials = { username: explicitUser ?? 'furion', password: fromEnvPassword };
    return cachedCredentials;
  }

  const passwordFile = process.env.FURION_ADMIN_PASSWORD_FILE;
  if (passwordFile !== undefined && passwordFile.length > 0) {
    const found = readCredentialFile(path.resolve(passwordFile));
    if (found !== null) {
      cachedCredentials = { username: explicitUser ?? found.username, password: found.password };
      return cachedCredentials;
    }
  }

  const candidates: string[] = [];
  if (state?.initialAdminPath !== undefined && state.initialAdminPath !== null) {
    candidates.push(state.initialAdminPath);
  }
  if (state?.dataDir !== undefined) {
    // real-host-start.mjs 在登录清掉 initial-admin.json 前留的副本。
    candidates.push(path.join(state.dataDir, 'real-host-admin.json'));
    candidates.push(path.join(state.dataDir, 'furion-identity', 'initial-admin.json'));
  }
  candidates.push(path.join(os.tmpdir(), 'furion-real-host', `data-${hostPort}`, 'real-host-admin.json'));
  candidates.push(path.join(os.tmpdir(), 'furion-real-host', `data-${hostPort}`, 'furion-identity', 'initial-admin.json'));
  candidates.push(path.join(repoRoot, 'backend', 'samples', 'Furion.Samples.Host', 'furion-data', 'furion-identity', 'initial-admin.json'));

  for (const file of candidates) {
    const found = readCredentialFile(file);
    if (found !== null) {
      cachedCredentials = { username: explicitUser ?? found.username, password: found.password };
      return cachedCredentials;
    }
  }

  throw new Error(
    '无法获取真实宿主管理员口令。已尝试：' + candidates.join(', ') +
    '\n修复方式（任选其一）：' +
    '\n  1) 让 Playwright 自动启动隔离宿主：unset FURION_ADMIN_PASSWORD 后直接跑 pnpm exec playwright test -c playwright.real-host.config.ts；' +
    '\n  2) 手工启动宿主并设置 FURION_ADMIN_PASSWORD；' +
    '\n  3) 设置 FURION_ADMIN_PASSWORD_FILE 指向含 username/password 的 JSON。'
  );
}

/** 一次真实登录得到的控制台会话。 */
export interface ConsoleSession {
  /** 访问令牌，用于 API 断言与清理。 */
  accessToken: string;
  /** 刷新令牌，用于把浏览器恢复到已登录状态。 */
  refreshToken: string;
  /** 用户名。 */
  username: string;
}

/** 组装 Bearer 请求头。 */
export function authHeaders(session: ConsoleSession): Record<string, string> {
  return { Authorization: 'Bearer ' + session.accessToken };
}

/** 通过真实管理面登录端点取得会话；失败时给出明确的阻塞原因。 */
export async function apiLogin(request: APIRequestContext): Promise<ConsoleSession> {
  const providersResponse = await request.get(apiBase + '/auth/providers');
  if (!providersResponse.ok()) {
    throw new Error(
      `真实宿主管理面不可达：GET ${apiBase}/auth/providers 返回 HTTP ${providersResponse.status()}。` +
      '请确认宿主已启动（dotnet run --project backend/samples/Furion.Samples.Host）、端口与前缀正确。'
    );
  }

  const providers = (await providersResponse.json()) as Array<{ pluginId?: unknown }>;
  if (!Array.isArray(providers) || !providers.some((provider) => provider.pluginId === authProvider)) {
    throw new Error(
      `宿主没有可用的认证插件 ${authProvider}；实际返回 ${JSON.stringify(providers)}。` +
      '请确认 furion-identity 已激活（Development 环境）。'
    );
  }

  const credentials = resolveCredentials();
  const loginResponse = await request.post(apiBase + '/auth/' + encodeURIComponent(authProvider) + '/login', {
    data: { username: credentials.username, password: credentials.password }
  });
  if (!loginResponse.ok()) {
    const body = await loginResponse.text();
    throw new Error(
      `真实登录失败：HTTP ${loginResponse.status()}，${body.slice(0, 400)}。` +
      `\n用户名 ${credentials.username}；口令来自环境变量或初始管理员凭据文件。` +
      '\n若凭据文件已被宿主清理，请重启隔离宿主或设置 FURION_ADMIN_PASSWORD。'
    );
  }

  const payload = (await loginResponse.json()) as {
    username?: unknown;
    tokens?: { accessToken?: unknown; refreshToken?: unknown };
  };
  const accessToken = payload.tokens?.accessToken;
  const refreshToken = payload.tokens?.refreshToken;
  if (typeof accessToken !== 'string' || typeof refreshToken !== 'string' || accessToken.length === 0 || refreshToken.length === 0) {
    throw new Error('真实登录响应缺少 tokens.accessToken / tokens.refreshToken：' + JSON.stringify(payload).slice(0, 400));
  }

  return {
    accessToken,
    refreshToken,
    username: typeof payload.username === 'string' ? payload.username : credentials.username
  };
}

/** 把真实刷新令牌注入浏览器存储，让页面按真实会话启动。 */
export async function signInPage(page: Page, session: ConsoleSession): Promise<void> {
  const refreshToken = currentRefreshToken ?? session.refreshToken;
  await page.addInitScript(
    ([nextRefreshToken, provider]: [string, string]) => {
      // 只在没有会话时写入：同一页面后续导航会带上刷新后轮换的新令牌。
      if (window.localStorage.getItem('furion.sandbox.refresh') === null) {
        window.localStorage.setItem('furion.sandbox.refresh', nextRefreshToken);
        window.localStorage.setItem('furion.sandbox.provider', provider);
      }
    },
    [refreshToken, authProvider] as [string, string]
  );
}

/** 等待控制台外壳（已登录）就绪，并记录页面里轮换后的刷新令牌。 */
export async function waitForConsoleReady(page: Page): Promise<void> {
  await expect(page.getByRole('link', { name: '插件', exact: true }).first()).toBeVisible({ timeout: 30_000 });
  await expect(page.locator('h1').first()).toBeVisible();
  await expect(page.getByRole('heading', { name: '欢迎回来' })).toHaveCount(0);
  const rotated = await page
    .evaluate(() => window.localStorage.getItem('furion.sandbox.refresh'))
    .catch(() => null);
  if (rotated !== null && rotated.length > 0) currentRefreshToken = rotated;
}

/** 以真实会话打开控制台路由（相对 baseURL 的路径，例如 `zh-CN/plugins/`）。 */
export async function openConsole(page: Page, session: ConsoleSession, route: string): Promise<void> {
  await signInPage(page, session);
  await page.goto(route, { waitUntil: 'domcontentloaded' });
  await waitForConsoleReady(page);
}

/** 插件列表条目（只保留断言需要的字段）。 */
export interface PluginSummary {
  pluginId: string;
  name: string;
  state: string;
  source: string;
  system: boolean;
}

/** 读取真实插件列表。 */
export async function getPlugins(request: APIRequestContext, session: ConsoleSession): Promise<PluginSummary[]> {
  const response = await request.get(apiBase + '/plugins', { headers: authHeaders(session) });
  if (!response.ok()) throw new Error('GET /plugins 失败：HTTP ' + response.status());
  const payload = (await response.json()) as { items?: PluginSummary[] };
  return Array.isArray(payload.items) ? payload.items : [];
}

/** 读取单个插件详情；插件不存在（404）时返回 null。 */
export async function getPluginDetail(
  request: APIRequestContext,
  session: ConsoleSession,
  pluginId: string
): Promise<{ identity?: { state?: string }; deployment?: { source?: string } } | null> {
  const response = await request.get(apiBase + '/plugins/' + encodeURIComponent(pluginId), {
    headers: authHeaders(session)
  });
  if (response.status() === 404) return null;
  if (!response.ok()) throw new Error('GET /plugins/' + pluginId + ' 失败：HTTP ' + response.status());
  return (await response.json()) as { identity?: { state?: string }; deployment?: { source?: string } };
}

/** 当前打开的模态框；Astryx 的 Dialog 与 AlertDialog 都渲染为原生 dialog 元素。 */
export function openedDialog(page: Page) {
  return page.locator('dialog[open]');
}

/**
 * 关闭当前打开的覆盖层
 *
 * 安装或生命周期操作后任务托盘可能自动打开，模态层会挡住后续操作；
 * 这里按 Esc 逐层关闭，直到没有打开的 dialog。
 */
export async function dismissOverlays(page: Page): Promise<void> {
  for (let attempt = 0; attempt < 3; attempt += 1) {
    if (await page.locator('dialog[open]').count() === 0) return;
    await page.keyboard.press('Escape');
    await page.waitForTimeout(120);
  }
}

/** 卸载测试插件；不存在视为已清理。 */
export async function deletePlugin(request: APIRequestContext, session: ConsoleSession, pluginId: string): Promise<void> {
  const response = await request.delete(
    apiBase + '/plugins/' + encodeURIComponent(pluginId) + '?confirmSystem=false&removeData=false',
    { headers: authHeaders(session) }
  );
  if (response.ok() || response.status() === 404) return;
  const body = await response.text();
  // 管理面把“未安装”表达为 400 + plugin.not_found，清理阶段按已清理处理。
  if (response.status() === 400 && body.includes('plugin.not_found')) return;
  throw new Error('清理测试插件失败：HTTP ' + response.status() + ' ' + body.slice(0, 300));
}

/** 读取运行时配置项的值；键不存在时返回 null。 */
export async function getSettingsValue(
  request: APIRequestContext,
  session: ConsoleSession,
  key: string
): Promise<string | null> {
  const response = await request.get(apiBase + '/settings', { headers: authHeaders(session) });
  if (!response.ok()) throw new Error('GET /settings 失败：HTTP ' + response.status());
  const payload = (await response.json()) as { entries?: Array<{ key?: string; value?: string | null }> };
  const entries = Array.isArray(payload.entries) ? payload.entries : [];
  // 配置面按“运行时提供程序在前、静态配置在后”列出；第一个同名键即运行时写入的值。
  for (const entry of entries) {
    if (entry.key === key) {
      return entry.value ?? null;
    }
  }
  return null;
}

/** 全部受信作者指纹。 */
export async function getTrustedAuthorFingerprints(
  request: APIRequestContext,
  session: ConsoleSession
): Promise<string[]> {
  const response = await request.get(apiBase + '/plugins/trusted-authors', { headers: authHeaders(session) });
  if (!response.ok()) throw new Error('GET /plugins/trusted-authors 失败：HTTP ' + response.status());
  const payload = (await response.json()) as Array<{ fingerprint?: unknown }>;
  if (!Array.isArray(payload)) return [];
  return payload
    .map((entry) => (typeof entry.fingerprint === 'string' ? entry.fingerprint : null))
    .filter((fingerprint): fingerprint is string => fingerprint !== null);
}

/** 触发样例插件事件，用于观测面断言（匿名端点，无需令牌）。 */
export async function publishDemoEvent(request: APIRequestContext): Promise<void> {
  const response = await request.post(apiBase + '/plugin-demo/demo/ping');
  if (!response.ok()) {
    throw new Error('触发样例事件失败：POST /plugin-demo/demo/ping HTTP ' + response.status());
  }
}

/**
 * 浏览器诊断收集器
 *
 * 默认任何 console error/warning 与 pageerror 都让用例失败；
 * 用例可以用 `allowResourceFailure` 显式登记“已确认的预期资源失败”（按响应 URL 匹配），
 * 并在用例里写明原因，避免把真实缺陷静默吞掉。
 */
export interface ConsoleDiagnostics {
  /** 已收集的诊断文案。 */
  readonly messages: string[];
  /** 登记允许的浏览器资源加载失败（按实际响应 URL 匹配）。 */
  allowResourceFailure(urlPattern: RegExp): void;
}

/**
 * 真实宿主 test 入口
 *
 * - `session`：整个 worker 复用的真实登录会话。宿主的登录端点有按 IP 的
 *   10 次/分钟限流（Furion:RequestSecurity:IpLimitPermitLimit 默认 10），
 *   每个用例各登录一次会把真实宿主打到 429，所以只在 worker 启动时登录一次。
 * - `diagnostics`：auto 夹具，任何浏览器 error/warning 都让用例失败；
 *   `FURION_EXPECT_CONSOLE_CLEAN=0` 可显式关闭该断言（仅用于排查宿主自身噪音）。
 */
export const test = base.extend<
  { diagnostics: ConsoleDiagnostics; session: ConsoleSession },
  { workerSession: ConsoleSession }
>({
  workerSession: [
    async ({ playwright }, use) => {
      const api = await playwright.request.newContext({ baseURL: hostUrl });
      try {
        const session = await apiLogin(api);
        currentRefreshToken = session.refreshToken;
        await use(session);
      } finally {
        await api.dispose();
      }
    },
    { scope: 'worker' }
  ],
  session: async ({ workerSession }, use) => {
    await use(workerSession);
  },
  diagnostics: [
    async ({ page }, use) => {
      const messages: string[] = [];
      const resourceFailures: Array<{ url: string; status: number }> = [];
      const allowedResourceFailures: RegExp[] = [];

      page.on('console', (message) => {
        if (message.type() === 'error' || message.type() === 'warning') {
          const location = message.location();
          const suffix = location.url.length > 0 ? ' [' + location.url + ']' : '';
          messages.push(message.type() + ': ' + message.text().split('\n')[0] + suffix);
        }
      });
      page.on('pageerror', (error) => messages.push('pageerror: ' + error.message));
      page.on('response', (response) => {
        if (response.status() >= 400) resourceFailures.push({ url: response.url(), status: response.status() });
      });

      const diagnostics: ConsoleDiagnostics = {
        messages,
        allowResourceFailure: (urlPattern: RegExp) => {
          allowedResourceFailures.push(urlPattern);
        }
      };
      await use(diagnostics);

      if (process.env.FURION_EXPECT_CONSOLE_CLEAN === '0') return;
      // 浏览器的资源 404 文案不带 URL，用同页面观察到的失败响应把 URL 对回去；
      // 只有登记过的 URL 才允许，其余仍按失败处理。
      const unexpected = messages.filter((message) => {
        if (!message.startsWith('error: Failed to load resource')) return true;
        return !resourceFailures.some(
          (failure) => allowedResourceFailures.some((pattern) => pattern.test(failure.url))
        );
      });
      expect(
        unexpected,
        '真实宿主用例出现浏览器诊断：\n' + unexpected.join('\n') + '\n失败响应：' + JSON.stringify(resourceFailures)
      ).toEqual([]);
    },
    { auto: true }
  ]
});

export { expect };
