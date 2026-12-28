import {
  apiBase,
  authHeaders,
  expect,
  hostUrl,
  prefix,
  resolveCredentials,
  signInPage,
  test,
  waitForConsoleReady,
} from './fixtures';

const SKIP_REASON =
  '当前宿主前缀为 ' +
  prefix +
  '；非默认前缀专项需要以 FURION_PREFIX=ops FURION_HOST_PORT=5121 启动宿主（node scripts/real-host-start.mjs 会用隔离临时数据目录），再用同一组环境变量运行 Playwright。示例宿主自带根前端插件，/admin 与其根槽端点 admin/settings 冲突，故专项使用 /ops。';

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
    await expect(page.getByRole('heading', { name: '登录控制台' })).toBeVisible();
    await expect(page.getByRole('textbox', { name: /^用户名/ })).toBeVisible();

    expect(assetUrls.length, '登录页应加载 _next 静态资源').toBeGreaterThan(0);
    for (const asset of assetUrls) {
      expect(new URL(asset).pathname.startsWith(prefix + '/'), asset + ' 应位于前缀 ' + prefix + ' 下').toBe(true);
    }

    const shell = await request.get(apiBase + '/');
    expect(shell.status(), '控制台挂载点应可访问').toBe(200);
  });

  test('前缀下真实登录、刷新与 query 深链保持', async ({ page, request, session }) => {
    const credentials = resolveCredentials();
    await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
    await page.getByRole('textbox', { name: /^用户名/ }).fill(credentials.username);
    await page.getByLabel('口令').fill(credentials.password);
    await page.getByRole('button', { name: '登录' }).click();

    await expect(page).toHaveURL(new RegExp(escapeRegExp(prefix) + '/zh-CN/overview/'), { timeout: 30_000 });
    await waitForConsoleReady(page);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('总览');
    expect(new URL(page.url()).pathname.startsWith(prefix + '/')).toBe(true);

    await page.reload({ waitUntil: 'domcontentloaded' });
    await waitForConsoleReady(page);
    expect(new URL(page.url()).pathname.startsWith(prefix + '/')).toBe(true);

    await page.goto('zh-CN/plugins/?view=attention', { waitUntil: 'domcontentloaded' });
    await waitForConsoleReady(page);
    await page.reload({ waitUntil: 'domcontentloaded' });
    await waitForConsoleReady(page);
    await expect(page).toHaveURL(/view=attention/);

    const bootstrap = await request.get(apiBase + '/frontend', { headers: authHeaders(session) });
    expect(bootstrap.status()).toBe(200);
    const payload = (await bootstrap.json()) as { apiPrefix?: string };
    expect(payload.apiPrefix).toBe(prefix);
  });

  test('旧前缀与宿主根不再提供控制台外壳，未知路由 404', async ({ request, session }) => {
    const movedPaths = [
      hostUrl + '/zh-CN/login/',
      hostUrl + '/',
      hostUrl + (prefix === '/ops' ? '/furion' : '/ops') + '/zh-CN/login/',
    ];
    for (const path of movedPaths) {
      const response = await request.get(path);
      if (response.status() === 404) continue;
      expect(response.status(), path + ' 应返回 404 或根前端页面').toBe(200);
      const html = await response.text();
      expect(html, path + ' 不应再提供控制台外壳').not.toContain('Furion Sandbox · 微内核插件控制台');
    }

    expect((await request.get(apiBase + '/')).status()).toBe(200);
    expect((await request.get(apiBase + '/zh-CN/nope/deep/path')).status()).toBe(404);

    const bootstrap = await request.get(apiBase + '/frontend', { headers: authHeaders(session) });
    const payload = (await bootstrap.json()) as { apiPrefix?: string };
    expect(payload.apiPrefix).toBe(prefix);
  });

  test('前缀下宿主根按语言重定向到控制台', async ({ page, session }) => {
    await signInPage(page, session);
    await page.goto(hostUrl + prefix + '/', { waitUntil: 'domcontentloaded' });
    await expect(page).toHaveURL(new RegExp(escapeRegExp(hostUrl + prefix) + '/(zh-CN|en)/(apps|overview)/'), {
      timeout: 30_000,
    });
    await waitForConsoleReady(page);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('总览');
  });
});
