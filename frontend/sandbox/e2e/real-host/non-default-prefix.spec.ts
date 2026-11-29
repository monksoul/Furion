import {
  apiBase,
  authHeaders,
  expect,
  hostUrl,
  prefix,
  resolveCredentials,
  signInPage,
  test,
  waitForConsoleReady
} from './fixtures';

/**
 * 非默认 RoutePrefix 专项
 *
 * 默认示例宿主前缀是 /furion；本 spec 只在宿主以非默认前缀启动时执行，
 * 默认前缀下整组显式跳过并说明如何运行，不伪造通过：
 *
 *   FURION_PREFIX=/admin FURION_HOST_PORT=5121 pnpm exec playwright test -c playwright.real-host.config.ts
 *
 * 覆盖：前缀下静态资源与登录页、真实登录/刷新/深链 query、引导载荷前缀、
 * 旧前缀与宿主根不再提供控制台、未知多段路由 404。
 */

/** 非默认前缀宿主未启动时的跳过说明。 */
const SKIP_REASON =
  '当前宿主前缀为 ' + prefix + '；非默认前缀专项需要以 FURION_PREFIX=/admin FURION_HOST_PORT=5121 启动宿主（node scripts/real-host-start.mjs 会用隔离临时数据目录），再用同一组环境变量运行 Playwright';

/** 转义正则里的特殊字符。 */
function escapeRegExp(value: string): string {
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

test.describe('非默认 RoutePrefix 专项', () => {
  test.skip(prefix === '/furion', SKIP_REASON);

  test('前缀下登录页可用且静态资源全部落在该前缀下', async ({ page, request }) => {
    const assetUrls: string[] = [];
    page.on('request', (requestEvent) => {
      const url = new URL(requestEvent.url());
      if (url.pathname.includes('/_next/')) assetUrls.push(requestEvent.url());
    });

    await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
    await expect(page.getByRole('heading', { name: '欢迎回来' })).toBeVisible();
    await expect(page.getByLabel('用户名')).toBeVisible();

    expect(assetUrls.length, '登录页应加载 _next 静态资源').toBeGreaterThan(0);
    for (const asset of assetUrls) {
      expect(new URL(asset).pathname.startsWith(prefix + '/'), asset + ' 应位于前缀 ' + prefix + ' 下').toBe(true);
    }

    // 控制台挂载点本身由管理槽的静态壳承载。
    const shell = await request.get(apiBase + '/');
    expect(shell.status(), '控制台挂载点应可访问').toBe(200);
  });

  test('前缀下真实登录、刷新与 query 深链保持', async ({ page, request, session }) => {
    const credentials = resolveCredentials();
    await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
    await page.getByLabel('用户名').fill(credentials.username);
    await page.getByLabel('口令').fill(credentials.password);
    await page.getByRole('button', { name: '登录' }).click();

    await expect(page).toHaveURL(new RegExp(escapeRegExp(prefix) + '/zh-CN/overview/'), { timeout: 30_000 });
    await waitForConsoleReady(page);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('总览');
    expect(new URL(page.url()).pathname.startsWith(prefix + '/')).toBe(true);

    // 整页刷新后会话与前缀都不漂移。
    await page.reload({ waitUntil: 'domcontentloaded' });
    await waitForConsoleReady(page);
    expect(new URL(page.url()).pathname.startsWith(prefix + '/')).toBe(true);

    // query 深链刷新后仍保留视图参数。
    await page.goto('zh-CN/plugins/?view=attention', { waitUntil: 'domcontentloaded' });
    await waitForConsoleReady(page);
    await page.reload({ waitUntil: 'domcontentloaded' });
    await waitForConsoleReady(page);
    await expect(page).toHaveURL(/view=attention/);

    // 引导载荷公布的前缀与宿主配置一致（前端所有 API 都据此拼地址）。
    const bootstrap = await request.get(apiBase + '/frontend', { headers: authHeaders(session) });
    expect(bootstrap.status()).toBe(200);
    const payload = (await bootstrap.json()) as { apiPrefix?: string };
    expect(payload.apiPrefix).toBe(prefix);
  });

  test('旧前缀与宿主根不再提供控制台，未知路由 404', async ({ request, session }) => {
    const movedPaths = [
      hostUrl + '/zh-CN/login/',
      hostUrl + '/',
      hostUrl + (prefix === '/admin' ? '/furion' : '/admin') + '/zh-CN/login/'
    ];
    for (const path of movedPaths) {
      const response = await request.get(path);
      expect(response.status(), path + ' 不应再提供控制台').toBe(404);
    }

    // 前缀下的控制台壳仍可访问，未知多段路由按静态边界返回 404。
    expect((await request.get(apiBase + '/')).status()).toBe(200);
    expect((await request.get(apiBase + '/zh-CN/nope/deep/path')).status()).toBe(404);

    // 前缀变动后 API 前缀同步移动。
    const bootstrap = await request.get(apiBase + '/frontend', { headers: authHeaders(session) });
    const payload = (await bootstrap.json()) as { apiPrefix?: string };
    expect(payload.apiPrefix).toBe(prefix);
  });

  test('前缀下宿主根按语言重定向到控制台', async ({ page, session }) => {
    await signInPage(page, session);
    await page.goto(hostUrl + prefix + '/', { waitUntil: 'domcontentloaded' });
    await expect(page).toHaveURL(
      new RegExp(escapeRegExp(hostUrl + prefix) + '/(zh-CN|en)/overview/'),
      { timeout: 30_000 }
    );
    await waitForConsoleReady(page);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('总览');
  });
});
