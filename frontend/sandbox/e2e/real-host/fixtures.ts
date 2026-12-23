import { test as base, expect, type APIRequestContext, type Page } from '@playwright/test';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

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
export const hostUrl = (process.env.FURION_HOST_URL ?? `http://127.0.0.1:${hostPort}`).replace(/\/+$/, '');
export const prefix = normalizePrefix(process.env.FURION_PREFIX ?? '/furion');
export const apiBase = hostUrl + prefix;
export const isNonDefaultPrefix = prefix !== '/furion';
export const authProvider = process.env.FURION_AUTH_PROVIDER ?? 'furion-identity';
export const testPluginId = process.env.FURION_TEST_PLUGIN_ID ?? 'sample-static-frontend';
export const testTrustFingerprint = 'A1'.repeat(32);

export const CONFIG_TEST_KEY = 'Logging:LogLevel:Default';
export const CONFIG_TEST_VALUE = 'Debug';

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

function normalizePrefix(value: string): string {
  const trimmed = value.trim();
  if (trimmed.length === 0) return '/furion';
  const withLeading = trimmed.startsWith('/') ? trimmed : '/' + trimmed;
  return withLeading.replace(/\/+$/, '') || '/furion';
}

function statePath(): string {
  const explicit = process.env.FURION_REAL_HOST_STATE;
  if (explicit !== undefined && explicit.length > 0) return explicit;
  const dataDir =
    process.env.FURION_REAL_HOST_DATA_DIR ?? path.join(os.tmpdir(), 'furion-real-host', `data-${hostPort}`);
  return path.join(dataDir, 'real-host-state.json');
}

interface RealHostState {
  url?: string;
  prefix?: string;
  dataDir?: string;
  initialAdminPath?: string | null;
}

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

let cachedCredentials: { username: string; password: string } | null = null;

let currentRefreshToken: string | null = null;

const E2E_ADMIN_PASSWORD = 'Furion-E2E-Change-2026!x';

let passwordPrepared = false;

function readCredentialFile(file: string): { username: string; password: string } | null {
  if (!fs.existsSync(file)) return null;
  try {
    const parsed = JSON.parse(fs.readFileSync(file, 'utf8')) as { username?: unknown; password?: unknown };
    if (typeof parsed.username === 'string' && typeof parsed.password === 'string' && parsed.password.length > 0) {
      return { username: parsed.username, password: parsed.password };
    }
  } catch {
    /* 换下一个来源 */
  }
  return null;
}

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
    candidates.push(path.join(state.dataDir, 'real-host-admin.json'));
    candidates.push(path.join(state.dataDir, 'furion-identity', 'initial-admin.json'));
  }
  candidates.push(path.join(os.tmpdir(), 'furion-real-host', `data-${hostPort}`, 'real-host-admin.json'));
  candidates.push(
    path.join(os.tmpdir(), 'furion-real-host', `data-${hostPort}`, 'furion-identity', 'initial-admin.json'),
  );
  candidates.push(
    path.join(
      repoRoot,
      'backend',
      'samples',
      'Furion.Samples.Host',
      'furion-data',
      'furion-identity',
      'initial-admin.json',
    ),
  );

  for (const file of candidates) {
    const found = readCredentialFile(file);
    if (found !== null) {
      cachedCredentials = { username: explicitUser ?? found.username, password: found.password };
      return cachedCredentials;
    }
  }

  throw new Error(
    '无法获取真实宿主管理员口令。已尝试：' +
      candidates.join(', ') +
      '\n修复方式（任选其一）：' +
      '\n  1) 让 Playwright 自动启动隔离宿主：unset FURION_ADMIN_PASSWORD 后直接跑 pnpm exec playwright test -c playwright.real-host.config.ts；' +
      '\n  2) 手工启动宿主并设置 FURION_ADMIN_PASSWORD；' +
      '\n  3) 设置 FURION_ADMIN_PASSWORD_FILE 指向含 username/password 的 JSON。',
  );
}

export interface ConsoleSession {
  accessToken: string;
  refreshToken: string;
  username: string;
}

export function authHeaders(session: ConsoleSession): Record<string, string> {
  return { Authorization: 'Bearer ' + session.accessToken };
}

export async function apiLogin(request: APIRequestContext): Promise<ConsoleSession> {
  const providersResponse = await request.get(apiBase + '/auth/providers');
  if (!providersResponse.ok()) {
    throw new Error(
      `真实宿主管理面不可达：GET ${apiBase}/auth/providers 返回 HTTP ${providersResponse.status()}。` +
        '请确认宿主已启动（dotnet run --project backend/samples/Furion.Samples.Host）、端口与前缀正确。',
    );
  }

  const providers = (await providersResponse.json()) as Array<{ pluginId?: unknown }>;
  if (!Array.isArray(providers) || !providers.some((provider) => provider.pluginId === authProvider)) {
    throw new Error(
      `宿主没有可用的认证插件 ${authProvider}；实际返回 ${JSON.stringify(providers)}。` +
        '请确认 furion-identity 已激活（Development 环境）。',
    );
  }

  const credentials = resolveCredentials();
  return loginWith(request, credentials.username, credentials.password);
}

async function loginWith(request: APIRequestContext, username: string, password: string): Promise<ConsoleSession> {
  const loginResponse = await request.post(apiBase + '/auth/' + encodeURIComponent(authProvider) + '/login', {
    data: { username, password },
  });
  if (!loginResponse.ok()) {
    const body = await loginResponse.text();
    throw new Error(
      `真实登录失败：HTTP ${loginResponse.status()}，${body.slice(0, 400)}。` +
        `\n用户名 ${username}；口令来自环境变量或初始管理员凭据文件。` +
        '\n若凭据文件已被宿主清理，请重启隔离宿主或设置 FURION_ADMIN_PASSWORD。',
    );
  }

  const payload = (await loginResponse.json()) as {
    username?: unknown;
    tokens?: { accessToken?: unknown; refreshToken?: unknown };
  };
  const accessToken = payload.tokens?.accessToken;
  const refreshToken = payload.tokens?.refreshToken;
  if (
    typeof accessToken !== 'string' ||
    typeof refreshToken !== 'string' ||
    accessToken.length === 0 ||
    refreshToken.length === 0
  ) {
    throw new Error(
      '真实登录响应缺少 tokens.accessToken / tokens.refreshToken：' + JSON.stringify(payload).slice(0, 400),
    );
  }

  return {
    accessToken,
    refreshToken,
    username: typeof payload.username === 'string' ? payload.username : username,
  };
}

export async function prepareAdminSession(request: APIRequestContext): Promise<ConsoleSession> {
  if (passwordPrepared) {
    const credentials = resolveCredentials();
    return loginWith(request, credentials.username, credentials.password);
  }

  const credentials = resolveCredentials();
  let session: ConsoleSession;
  try {
    session = await apiLogin(request);
  } catch (initialError) {
    try {
      session = await loginWith(request, credentials.username, E2E_ADMIN_PASSWORD);
      cachedCredentials = { username: credentials.username, password: E2E_ADMIN_PASSWORD };
      passwordPrepared = true;
      persistAdminPassword(credentials.username, E2E_ADMIN_PASSWORD);
      return session;
    } catch {
      throw initialError;
    }
  }

  const changed = await request.post(apiBase + '/furion-identity/profile/password', {
    headers: authHeaders(session),
    data: { currentPassword: credentials.password, newPassword: E2E_ADMIN_PASSWORD },
  });
  if (changed.status() === 204) {
    cachedCredentials = { username: credentials.username, password: E2E_ADMIN_PASSWORD };
    passwordPrepared = true;
    persistAdminPassword(credentials.username, E2E_ADMIN_PASSWORD);
    return apiLogin(request);
  }

  if (changed.status() === 400) {
    try {
      const renewed = await loginWith(request, credentials.username, E2E_ADMIN_PASSWORD);
      cachedCredentials = { username: credentials.username, password: E2E_ADMIN_PASSWORD };
      passwordPrepared = true;
      persistAdminPassword(credentials.username, E2E_ADMIN_PASSWORD);
      return renewed;
    } catch {
      /* 新口令不可用 */
    }
  }

  const body = await changed.text();
  throw new Error(
    `初始化管理员改密失败：POST profile/password 返回 HTTP ${changed.status()}，${body.slice(0, 400)}。` +
      '请确认种子管理员仍处于“首次登录需改密”状态且新口令满足宿主口令策略。',
  );
}

function persistAdminPassword(username: string, password: string): void {
  const file =
    state?.initialAdminPath ?? (state?.dataDir === undefined ? null : path.join(state.dataDir, 'real-host-admin.json'));
  if (file === null) return;
  try {
    fs.writeFileSync(file, JSON.stringify({ username, password }), 'utf8');
  } catch {
    /* 状态文件不可写时忽略 */
  }
}

export async function signInPage(page: Page, session: ConsoleSession): Promise<void> {
  const refreshToken = currentRefreshToken ?? session.refreshToken;
  await page.addInitScript(
    ([nextRefreshToken, provider]: [string, string]) => {
      if (window.localStorage.getItem('furion.sandbox.refresh') === null) {
        window.localStorage.setItem('furion.sandbox.refresh', nextRefreshToken);
        window.localStorage.setItem('furion.sandbox.provider', provider);
      }
    },
    [refreshToken, authProvider] as [string, string],
  );
}

export async function waitForConsoleReady(page: Page): Promise<void> {
  await expect(
    page
      .getByRole('link', { name: '插件', exact: true })
      .or(page.getByRole('link', { name: '应用', exact: true }))
      .first(),
  ).toBeVisible({ timeout: 30_000 });
  await expect(page.locator('h1').first()).toBeVisible();
  await expect(page.getByRole('heading', { name: '登录控制台' })).toHaveCount(0);
  const rotated = await page.evaluate(() => window.localStorage.getItem('furion.sandbox.refresh')).catch(() => null);
  if (rotated !== null && rotated.length > 0) currentRefreshToken = rotated;
}

export async function openConsole(page: Page, session: ConsoleSession, route: string): Promise<void> {
  await signInPage(page, session);
  await page.goto(route, { waitUntil: 'domcontentloaded' });
  await waitForConsoleReady(page);
}

export interface PluginSummary {
  pluginId: string;
  name: string;
  state: string;
  source: string;
  system: boolean;
}

export async function getPlugins(request: APIRequestContext, session: ConsoleSession): Promise<PluginSummary[]> {
  const response = await request.get(apiBase + '/plugins', { headers: authHeaders(session) });
  if (!response.ok()) throw new Error('GET /plugins 失败：HTTP ' + response.status());
  const payload = (await response.json()) as { items?: PluginSummary[] };
  return Array.isArray(payload.items) ? payload.items : [];
}

export async function getPluginDetail(
  request: APIRequestContext,
  session: ConsoleSession,
  pluginId: string,
): Promise<{ identity?: { state?: string }; deployment?: { source?: string } } | null> {
  const response = await request.get(apiBase + '/plugins/' + encodeURIComponent(pluginId), {
    headers: authHeaders(session),
  });
  if (response.status() === 404) return null;
  if (!response.ok()) throw new Error('GET /plugins/' + pluginId + ' 失败：HTTP ' + response.status());
  return (await response.json()) as { identity?: { state?: string }; deployment?: { source?: string } };
}

export function openedDialog(page: Page) {
  return page.locator('dialog[open]');
}

export async function dismissOverlays(page: Page): Promise<void> {
  for (let attempt = 0; attempt < 3; attempt += 1) {
    if ((await page.locator('dialog[open]').count()) === 0) return;
    await page.keyboard.press('Escape');
    await page.waitForTimeout(120);
  }
}

export async function deletePlugin(
  request: APIRequestContext,
  session: ConsoleSession,
  pluginId: string,
): Promise<void> {
  const response = await request.delete(
    apiBase + '/plugins/' + encodeURIComponent(pluginId) + '?confirmSystem=false&removeData=false',
    { headers: authHeaders(session) },
  );
  if (response.ok() || response.status() === 404) return;
  const body = await response.text();
  if (response.status() === 400 && body.includes('plugin.not_found')) return;
  throw new Error('清理测试插件失败：HTTP ' + response.status() + ' ' + body.slice(0, 300));
}

export async function getSettingsValue(
  request: APIRequestContext,
  session: ConsoleSession,
  key: string,
): Promise<string | null> {
  const response = await request.get(apiBase + '/settings', { headers: authHeaders(session) });
  if (!response.ok()) throw new Error('GET /settings 失败：HTTP ' + response.status());
  const payload = (await response.json()) as { entries?: Array<{ key?: string; value?: string | null }> };
  const entries = Array.isArray(payload.entries) ? payload.entries : [];
  for (const entry of entries) {
    if (entry.key === key) {
      return entry.value ?? null;
    }
  }
  return null;
}

export async function getTrustedAuthorFingerprints(
  request: APIRequestContext,
  session: ConsoleSession,
): Promise<string[]> {
  const response = await request.get(apiBase + '/plugins/trusted-authors', { headers: authHeaders(session) });
  if (!response.ok()) throw new Error('GET /plugins/trusted-authors 失败：HTTP ' + response.status());
  const payload = (await response.json()) as Array<{ fingerprint?: unknown }>;
  if (!Array.isArray(payload)) return [];
  return payload
    .map((entry) => (typeof entry.fingerprint === 'string' ? entry.fingerprint : null))
    .filter((fingerprint): fingerprint is string => fingerprint !== null);
}

export async function publishDemoEvent(request: APIRequestContext): Promise<void> {
  const response = await request.post(apiBase + '/plugin-demo/demo/ping');
  if (!response.ok()) {
    throw new Error('触发样例事件失败：POST /plugin-demo/demo/ping HTTP ' + response.status());
  }
}

export interface ConsoleDiagnostics {
  readonly messages: string[];
  allowResourceFailure(urlPattern: RegExp): void;
}

export const test = base.extend<
  { diagnostics: ConsoleDiagnostics; session: ConsoleSession },
  { workerSession: ConsoleSession }
>({
  workerSession: [
    async ({ playwright }, use) => {
      const api = await playwright.request.newContext({ baseURL: hostUrl });
      try {
        const session = await prepareAdminSession(api);
        currentRefreshToken = session.refreshToken;
        await use(session);
      } finally {
        await api.dispose();
      }
    },
    { scope: 'worker' },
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
        },
      };
      await use(diagnostics);

      if (process.env.FURION_EXPECT_CONSOLE_CLEAN === '0') return;
      const unexpected = messages.filter((message) => {
        if (!message.startsWith('error: Failed to load resource')) return true;
        return !resourceFailures.some((failure) =>
          allowedResourceFailures.some((pattern) => pattern.test(failure.url)),
        );
      });
      expect(
        unexpected,
        '真实宿主用例出现浏览器诊断：\n' + unexpected.join('\n') + '\n失败响应：' + JSON.stringify(resourceFailures),
      ).toEqual([]);
    },
    { auto: true },
  ],
});

export { expect };
