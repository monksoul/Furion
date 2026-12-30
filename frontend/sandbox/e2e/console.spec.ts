import { test as base, expect, type Page } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { expectNoHorizontalOverflow, openConsole, waitForApi, waitForConsoleReady } from './support/wait';

type Diagnostics = {
  diagnostics: string[];
};

async function useClassicView(page: Page): Promise<void> {
  await page.addInitScript(() => {
    window.localStorage.setItem(
      'furion.sandbox.preferences',
      JSON.stringify({ state: { windowMode: false, railCollapsed: false }, version: 1 }),
    );
  });
}

const test = base.extend<Diagnostics>({
  diagnostics: async ({ page }, use) => {
    const messages: string[] = [];
    page.on('console', (message) => {
      if (message.type() === 'error' || message.type() === 'warning') {
        messages.push(message.type() + ': ' + message.text().split('\n')[0]);
      }
    });
    page.on('pageerror', (error) => messages.push('pageerror: ' + error.message));
    await use(messages);
  },
});

const workspacePages = [
  'overview',
  'plugins',
  'plugins?view=detail&id=demo',
  'plugins?view=trusted-authors',
  'plugins?view=attention',
  'access?view=audits',
  'apps',
  'runtime',
  'runtime?view=config',
  'runtime?view=scripts',
  'observe',
  'observe?eventType=Demo.Event',
  'observe?view=logs',
  'observe?view=discovery',
  'observe?view=metrics',
  'observe?view=watchdog',
  'account',
  'about',
];

for (const entry of workspacePages) {
  test('工作区无浏览器诊断 · ' + entry, async ({ page, diagnostics }) => {
    const queryIndex = entry.indexOf('?');
    const path = queryIndex >= 0 ? entry.slice(0, queryIndex) : entry;
    const query = queryIndex >= 0 ? entry.slice(queryIndex) : '';
    await mockConsole(page);
    await openConsole(page, 'zh-CN/' + path + '/' + query);
    expect(diagnostics, entry + ' 产生了浏览器诊断：\n' + diagnostics.join('\n')).toEqual([]);
  });
}

test('总览页显示实时日期与时间', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/overview/');
  await expect(page.getByText(/^\d{2}:\d{2}$/)).toBeVisible();
});

test('移动端总览不显示实时时钟', async ({ page }) => {
  await mockConsole(page);
  await page.setViewportSize({ width: 375, height: 812 });
  await openConsole(page, 'zh-CN/overview/');
  await expect(page.getByText(/^\d{2}:\d{2}$/)).toHaveCount(0);
});

test('主题切换只保留在账户偏好中', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/account/');
  await expect(page.getByRole('button', { name: '主题' })).toHaveCount(0);
  await expect(page.getByText('主题', { exact: true })).toBeVisible();
});

test('登录页无浏览器诊断且渲染凭据表单', async ({ page, diagnostics }) => {
  await mockConsole(page, { authenticated: false });
  const frontendRequests: string[] = [];
  page.on('request', (request) => {
    if (new URL(request.url()).pathname.endsWith('/frontend')) frontendRequests.push(request.url());
  });
  const providersLoaded = waitForApi(page, (url) => url.pathname.endsWith('/furion/auth/providers'));
  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: /登录控制台/ })).toBeVisible();
  await expect(page.getByRole('textbox', { name: /^用户名/ })).toBeVisible();
  await providersLoaded;
  expect(frontendRequests, '未登录页面匿名请求了 /frontend：' + frontendRequests.join(', ')).toEqual([]);
  expect(diagnostics, '登录页产生了浏览器诊断：\n' + diagnostics.join('\n')).toEqual([]);
});

test('审计视图按 outcome 单条呈现 Host.Restart 失败', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/access/?view=audits');

  const restartRows = page.getByRole('row').filter({ hasText: 'Host.Restart' });
  await expect(restartRows).toHaveCount(1);
  await expect(restartRows.getByText('异常')).toBeVisible();
  await expect(page.getByText('已受理')).toHaveCount(0);
});

test('插件详情展示信任状态、管理面契约、端点说明与依赖者', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/plugins/?view=detail&id=demo');

  await expect(page.getByText('Furion.Sandbox.Contracts.IPluginManagement')).toBeVisible();
  await expect(page.getByText('受信', { exact: true }).first()).toBeVisible();
  await expect(page.getByText('Greets the caller.')).toBeVisible();
  await expect(page.getByText('依赖当前插件的插件')).toBeVisible();
  await expect(page.getByText('furion-identity', { exact: true }).first()).toBeVisible();
});

test('插件详情可在应用中打开对应应用', async ({ page }) => {
  await mockConsole(page);
  await page.route('**/furion/demo/**', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'text/html',
      body: '<!doctype html><html><body>Demo application</body></html>',
    });
  });
  await openConsole(page, 'zh-CN/plugins/?view=detail&id=demo');

  await page.getByRole('button', { name: '在应用中打开' }).click();
  await expect(page).toHaveURL(/\/zh-CN\/plugins\/\?view=detail&id=demo$/);
  await expect(page.locator('.dp-window iframe[title="Demo"]')).toBeVisible();
});

test('运行时配置展示来源与覆盖标记', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/runtime/?view=config');

  await expect(page.getByText('/srv/furion/appsettings.json')).toBeVisible();
  await expect(page.getByText('被覆盖')).toBeVisible();
});

test('运行时宿主健康展示实例身份与启动时间', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/runtime/');

  await expect(page.getByText('instance-demo-1')).toBeVisible();
  await expect(page.getByText(/启动时间/).first()).toBeVisible();
});

test('看门狗明细展示超时记录与执行中守卫', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/observe/?view=watchdog');

  await expect(page.getByRole('heading', { name: '超时记录' })).toBeVisible();
  await expect(page.getByRole('heading', { name: '执行中守卫' })).toBeVisible();
  await expect(page.getByText('已取消').first()).toBeVisible();
  await expect(page.getByText('plugin:demo')).toBeVisible();
});

test('插件列表有依赖者时禁用重载并允许级联卸载', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/plugins/');

  await page.getByRole('button', { name: '更多操作：Demo' }).click();
  const reload = page.getByRole('menuitem', { name: /^重载/ });
  await expect(reload).toHaveAttribute('aria-disabled', 'true');
  await expect(page.getByText('有插件依赖它，不能重载')).toBeVisible();

  await page.getByRole('menuitem', { name: /^卸载/ }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByText('依赖者清单')).toBeVisible();
  await expect(dialog.getByText('furion-identity', { exact: true })).toBeVisible();
  await expect(dialog.getByText('同时级联卸载依赖者')).toBeVisible();
  await dialog.getByRole('button', { name: '取消' }).click();
});

test('全部应用打开应用首页而不是默认插件', async ({ page }) => {
  await useClassicView(page);
  await mockConsole(page);
  let pluginRequests = 0;
  page.on('request', (request) => {
    if (new URL(request.url()).pathname.endsWith('/plugins')) pluginRequests += 1;
  });
  await openConsole(page, 'zh-CN/overview/');

  await page.getByRole('link', { name: '应用', exact: true }).click();
  await expect(page).toHaveURL(/\/zh-CN\/apps\/$/);
  await expect(page.getByRole('heading', { name: '总览', level: 1 })).toBeVisible();
  await expect(page.getByText('全部应用', { exact: true })).toBeVisible();
  await expect(page.locator('iframe')).toHaveCount(0);
  await expect(page.getByText('Demo', { exact: true }).first()).toBeVisible();
  await expect(page.getByText('示例插件', { exact: true })).toBeVisible();
  await expect(page.getByText('/furion/demo/', { exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '安装插件', exact: true })).toBeVisible();

  const beforeRefresh = pluginRequests;
  await page.waitForTimeout(350);
  await page.getByRole('button', { name: '刷新' }).click();
  await expect.poll(() => pluginRequests).toBeGreaterThan(beforeRefresh);

  await page.getByRole('button', { name: '安装插件', exact: true }).click();
  await expect(page).toHaveURL(/\/zh-CN\/plugins\/\?view=install/);
});

test('应用卡片打开后全幅呈现插件，并可通过应用导航返回', async ({ page }) => {
  await useClassicView(page);
  await mockConsole(page);
  await page.route(/\/furion\/demo(?:\/.*)?$/, (route) =>
    route.fulfill({
      contentType: 'text/html',
      body: '<!doctype html><html><body><h1>Embedded Demo</h1></body></html>',
    }),
  );
  await openConsole(page, 'zh-CN/apps/');

  await page.getByRole('button', { name: '打开 Demo' }).click();
  await expect(page).toHaveURL(/\/zh-CN\/apps\/\?app=demo$/);
  await expect(page.locator('iframe[title="Demo"]')).toBeVisible();
  await expect(page.getByRole('button', { name: '返回应用列表' })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '插件详情' })).toHaveCount(0);

  await page.getByRole('link', { name: '总览', exact: true }).click();
  await expect(page).toHaveURL(/\/zh-CN\/apps\/$/);
  await expect(page.locator('iframe')).toHaveCount(0);
  await expect(page.getByRole('heading', { name: '总览', level: 1 })).toBeVisible();
});

test('根入口默认进入应用页并启用多窗视图与收起导航', async ({ page }) => {
  await mockConsole(page);
  await page.addInitScript(() => window.localStorage.setItem('furion.sandbox.locale', 'zh-CN'));
  await page.goto('/furion/', { waitUntil: 'domcontentloaded' });
  await expect(page).toHaveURL(/\/zh-CN\/apps\/$/);
  await waitForConsoleReady(page);
  await expect(page.getByRole('heading', { name: '总览', level: 1 })).toBeVisible();
  await expect(page.getByRole('button', { name: '多窗视图' })).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByRole('button', { name: '打开 Demo' })).toBeVisible();
  await expect(page.getByRole('button', { name: '展开导航' })).toBeVisible();
});

test('顶部应用与管理入口切换整个左侧菜单，应用通过 iframe 打开并可切换', async ({ page }) => {
  await useClassicView(page);
  await mockConsole(page);
  await page.route('**/furion/plugins*', (route) =>
    route.fulfill({
      contentType: 'application/json',
      body: JSON.stringify({
        items: [
          {
            pluginId: 'demo',
            name: 'Demo',
            version: '1.0.0',
            state: 'enabled',
            source: 'installed',
            slot: 'plugin',
            shape: 'inProcess',
            system: false,
            iconUrl: '/furion/icons/demo.svg',
            publicPath: '/furion/demo',
            installedAtUtc: '2026-01-02T03:04:05Z',
          },
          {
            pluginId: 'furion-openapi',
            name: 'OpenAPI 文档',
            version: '1.0.0',
            state: 'enabled',
            source: 'installed',
            slot: 'plugin',
            shape: 'inProcess',
            system: false,
            iconUrl: null,
            publicPath: '/furion/openapi',
            installedAtUtc: '2026-01-02T03:04:05Z',
          },
        ],
      }),
    }),
  );
  await page.route('**/furion/icons/demo.svg', (route) =>
    route.fulfill({
      contentType: 'image/svg+xml',
      body: '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24"><rect width="24" height="24" rx="6" fill="#2563eb"/></svg>',
    }),
  );
  await page.route(/\/furion\/demo(?:\/.*)?$/, (route) =>
    route.fulfill({
      contentType: 'text/html',
      body: '<!doctype html><html><body><h1>Embedded Demo</h1></body></html>',
    }),
  );
  await page.route(/\/furion\/openapi(?:\/.*)?$/, (route) =>
    route.fulfill({
      contentType: 'text/html',
      body: '<!doctype html><html><body><h1>Embedded OpenAPI</h1></body></html>',
    }),
  );

  await openConsole(page, 'zh-CN/apps/?app=demo', { shellOnly: true });

  await expect(page.getByRole('link', { name: '总览', exact: true })).toBeVisible();
  await expect(page.locator('iframe[title="Demo"]')).toHaveAttribute('src', '/furion/demo/');
  await expect(page.locator('iframe[title="Demo"]')).toBeVisible();
  await expect(page.frameLocator('iframe[title="Demo"]').getByRole('heading', { name: 'Embedded Demo' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Demo' })).toHaveAttribute('aria-current', 'page');
  await expect(page.getByRole('link', { name: 'Demo' }).locator('img')).toHaveAttribute('src', /^blob:/);
  const sidebar = page.getByRole('navigation', { name: '主导航' }).last();
  await expect(sidebar.getByRole('link', { name: 'Identity' })).toHaveCount(0);
  await expect(sidebar.getByRole('link', { name: 'Furion Sandbox' })).toHaveCount(0);

  await page.getByRole('link', { name: 'OpenAPI 文档' }).click();
  await expect(page).toHaveURL(/app=furion-openapi/);
  await expect(page.locator('iframe[title="OpenAPI 文档"]')).toBeVisible();
  await expect(
    page.frameLocator('iframe[title="OpenAPI 文档"]').getByRole('heading', { name: 'Embedded OpenAPI' }),
  ).toBeVisible();

  await page.getByRole('link', { name: '应用', exact: true }).click();
  await expect(page).toHaveURL(/\/zh-CN\/apps\/$/);
  await expect(page.getByText('全部应用', { exact: true })).toBeVisible();
  await expect(page.locator('iframe')).toHaveCount(0);

  await page.getByRole('link', { name: '管理' }).click();
  await expect(page).toHaveURL(/\/zh-CN\/overview\//);
  await expect(page.getByRole('link', { name: '插件', exact: true })).toBeVisible();
});

test('应用总览可以跳转到对应插件详情', async ({ page }) => {
  await useClassicView(page);
  await mockConsole(page);
  await openConsole(page, 'zh-CN/apps/');

  await page.getByRole('button', { name: '查看详情', exact: true }).first().click();
  await expect(page).toHaveURL(/\/zh-CN\/plugins\/\?view=detail&id=demo/);
  await expect(page.getByRole('heading', { name: '插件', level: 1 })).toBeVisible();
  await expect(page.getByText('示例插件', { exact: true })).toBeVisible();
});

test('应用 iframe 加载完成前显示加载态', async ({ page }) => {
  await mockConsole(page);
  await page.route(/\/furion\/demo(?:\/.*)?$/, async (route) => {
    await new Promise((resolve) => setTimeout(resolve, 1200));
    await route.fulfill({
      contentType: 'text/html',
      body: '<!doctype html><html><body><h1>Embedded Demo</h1></body></html>',
    });
  });

  await openConsole(page, 'zh-CN/apps/?app=demo', { shellOnly: true });
  await expect(page.getByText('加载中', { exact: true }).first()).toBeVisible();
  await expect(page.locator('iframe[title="Demo"]')).toBeVisible();
  await expect(page.getByText('加载中', { exact: true })).toHaveCount(0);
  await expect(page.frameLocator('iframe[title="Demo"]').getByRole('heading', { name: 'Embedded Demo' })).toBeVisible();
});

test('应用页面顶部刷新只重载 iframe', async ({ page }) => {
  await useClassicView(page);
  await mockConsole(page);
  let demoRequests = 0;
  await page.route(/\/furion\/demo(?:\/.*)?$/, (route) => {
    demoRequests += 1;
    return route.fulfill({
      contentType: 'text/html',
      body: '<!doctype html><html><body><h1>Embedded Demo</h1></body></html>',
    });
  });

  await openConsole(page, 'zh-CN/apps/?app=demo', { shellOnly: true });
  await expect(page.locator('iframe[title="Demo"]')).toBeVisible();
  const beforeRefresh = demoRequests;
  await page.getByRole('button', { name: '刷新' }).click();
  await expect.poll(() => demoRequests).toBeGreaterThan(beforeRefresh);
  await expect(page.locator('iframe[title="Demo"]')).toBeVisible();
  await expect(page.frameLocator('iframe[title="Demo"]').getByRole('heading', { name: 'Embedded Demo' })).toBeVisible();
});

test('应用 iframe 地址返回 404 时显示错误态而不是空白', async ({ page }) => {
  await useClassicView(page);
  await mockConsole(page);
  await page.route(/\/furion\/demo(?:\/.*)?$/, (route) =>
    route.fulfill({
      status: 404,
      contentType: 'text/html',
      body: '<!doctype html><html><body>Not Found</body></html>',
    }),
  );

  await openConsole(page, 'zh-CN/apps/?app=demo', { shellOnly: true });
  await expect(page.getByText('应用无法打开', { exact: true })).toBeVisible();
  await expect(page.getByText(/HTTP 404/).first()).toBeVisible();
  await expect(page.locator('iframe')).toHaveCount(0);
});

test('深链刷新保持 query 视图', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/plugins/?view=attention');
  await page.reload({ waitUntil: 'domcontentloaded' });
  await waitForConsoleReady(page);
  await expect(page).toHaveURL(/view=attention/);
  await expect(page.getByRole('heading', { name: '插件' })).toBeVisible();
});

test('插件辅助视图不显示插件筛选侧栏', async ({ page }) => {
  await mockConsole(page);
  await page.setViewportSize({ width: 1440, height: 900 });
  for (const entry of ['plugins/?view=install', 'plugins/?view=trusted-authors', 'plugins/?view=attention']) {
    await openConsole(page, 'zh-CN/' + entry);
    await expect(page.getByRole('heading', { level: 1, name: '插件' })).toBeVisible();
    await expect(page.getByRole('complementary')).toHaveCount(0);
  }

  await openConsole(page, 'zh-CN/plugins/');
  await expect(page.getByRole('complementary')).toHaveCount(1);
});

test('375px 无横向溢出', async ({ page }) => {
  await mockConsole(page);
  await page.setViewportSize({ width: 375, height: 812 });
  for (const entry of [
    'overview',
    'plugins',
    'observe?view=metrics',
    'observe?view=events',
    'observe?view=logs',
    'runtime?view=config',
  ]) {
    const queryIndex = entry.indexOf('?');
    const path = queryIndex >= 0 ? entry.slice(0, queryIndex) : entry;
    const query = queryIndex >= 0 ? entry.slice(queryIndex) : '';
    await openConsole(page, 'zh-CN/' + path + '/' + query);
    await expectNoHorizontalOverflow(page, entry + ' 在 375px');
  }

  await openConsole(page, 'zh-CN/overview/');
  const navToggle = page.getByRole('button', { name: '打开导航' });
  await expect(navToggle).toBeVisible();
  await navToggle.click();
  const drawer = page.locator('dialog[open]');
  await expect(drawer).toBeVisible();
  await expect(drawer.getByRole('link', { name: '插件' })).toBeVisible();
});

test('375px 登录页无横向溢出', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await page.setViewportSize({ width: 375, height: 812 });
  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: /登录控制台/ })).toBeVisible();
  await expectNoHorizontalOverflow(page, '登录页在 375px');
});

test('主题偏好持久化到根属性', async ({ page }) => {
  await mockConsole(page);
  await page.addInitScript(() => window.localStorage.setItem('furion.sandbox.theme', 'dark'));
  await openConsole(page, 'zh-CN/overview/', { theme: 'dark' });
});
