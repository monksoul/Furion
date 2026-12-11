import { expect, test, type Page } from '@playwright/test';
import { mockConsole, mockSetup } from './support/fixtures';
import { expectNoHorizontalOverflow } from './support/wait';

const LOGIN_OK = {
  tokens: {
    accessToken: 'access-token',
    refreshToken: 'refresh-token',
    accessTokenExpiresAtUtc: '2099-12-31T00:00:00Z',
  },
  username: 'furion',
  displayName: 'Furion Admin',
  roles: ['admin'],
};

async function mockLogin(page: Page): Promise<void> {
  await page.route('**/furion/auth/*/login', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(LOGIN_OK),
    });
  });
}

async function fillLogin(page: Page): Promise<void> {
  await page.getByLabel(/^用户名/).fill('furion');
  await page.getByLabel(/^口令/).fill('Valid1!Password');
}

async function fillSetupForm(page: Page): Promise<void> {
  await page.getByLabel(/^初始化令牌/).fill('setup-token-value');
  await page.getByLabel(/^管理员用户名/).fill('furion');
  await page.getByLabel(/^显示名/).fill('Furion Admin');
  await page.getByLabel(/^口令/).fill('Valid1!Password');
  await page.getByLabel(/^确认口令/).fill('Valid1!Password');
}

test('匿名登录页无初始化需求时正常登录且不请求控制台引导', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await mockLogin(page);
  const requests: string[] = [];
  page.on('request', (request) => requests.push(request.url()));

  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: '登录控制台' })).toBeVisible();
  expect(requests.some((url) => new URL(url).pathname === '/furion/frontend')).toBe(false);

  await fillLogin(page);
  await page.getByRole('button', { name: '登录' }).click();
  await expect(page).toHaveURL(/\/zh-CN\/overview\//);
});

test('需要初始化时登录页整页跳转初始化页', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await mockSetup(page, { setupRequired: true, setupAvailable: true });

  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page).toHaveURL(/\/zh-CN\/setup\//);
  await expect(page.getByRole('heading', { name: '初始化管理员' })).toBeVisible();
});

test('初始化提交成功后回到登录页并显示一次性提示', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await mockSetup(page, { setupRequired: true, setupAvailable: true });

  await page.goto('zh-CN/setup/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: '初始化管理员' })).toBeVisible();
  await fillSetupForm(page);
  await page.getByRole('button', { name: '创建管理员' }).click();

  await expect(page).toHaveURL(/\/zh-CN\/login\//);
  await expect(page.getByText('管理员已创建，请用新账号登录。')).toBeVisible();
});

test('初始化令牌错误时留在初始化页并提示', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await mockSetup(page, { setupRequired: true, setupAvailable: true, initialize: 'token-invalid' });

  await page.goto('zh-CN/setup/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: '初始化管理员' })).toBeVisible();
  await fillSetupForm(page);
  await page.getByRole('button', { name: '创建管理员' }).click();

  await expect(page.getByRole('alert').first()).toContainText('初始化令牌无效或已过期。');
  await expect(page).toHaveURL(/\/zh-CN\/setup\//);
});

test('初始化用户名不符合后端规则时就地提示且不提交', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await mockSetup(page, { setupRequired: true, setupAvailable: true });
  const requests: string[] = [];
  page.on('request', (request) => requests.push(request.url()));

  await page.goto('zh-CN/setup/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: '初始化管理员' })).toBeVisible();
  await page.getByLabel(/^初始化令牌/).fill('setup-token-value');
  await page.getByLabel(/^管理员用户名/).fill('1bad');
  await page.getByLabel(/^口令/).fill('Valid1!Password');
  await page.getByLabel(/^确认口令/).fill('Valid1!Password');
  await page.getByRole('button', { name: '创建管理员' }).click();

  await expect(page.getByText('用户名需以字母开头，只允许字母、数字、点、下划线和连字符。').first()).toBeVisible();
  expect(requests.some((url) => url.includes('/setup/initialize'))).toBe(false);
  await expect(page).toHaveURL(/\/zh-CN\/setup\//);
});

test('无需初始化时直接访问初始化页给出登录入口', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await mockSetup(page);

  await page.goto('zh-CN/setup/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: '初始化管理员' })).toBeVisible();
  await expect(page.getByText('已完成初始化')).toBeVisible();
  await expect(page.getByRole('link', { name: '登录' })).toHaveAttribute('href', /\/zh-CN\/login\/$/);
  await expect(page.getByRole('link', { name: '返回总览' })).toHaveAttribute('href', /\/zh-CN\/overview\/$/);
});

test('初始化状态接口失败时登录页仍可登录', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await mockLogin(page);
  await page.route('**/furion/*/setup/status', async (route) => {
    await route.fulfill({
      status: 404,
      contentType: 'application/problem+json',
      body: JSON.stringify({ code: 'identity.unsupported', detail: 'not found' }),
    });
  });

  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: '登录控制台' })).toBeVisible();
  await fillLogin(page);
  await page.getByRole('button', { name: '登录' }).click();
  await expect(page).toHaveURL(/\/zh-CN\/overview\//);
});

test('初始化页在窄屏与宽屏均无横向溢出', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await mockSetup(page, { setupRequired: true, setupAvailable: true });

  for (const width of [375, 1280]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto('zh-CN/setup/', { waitUntil: 'domcontentloaded' });
    await expect(page.getByRole('heading', { name: '初始化管理员' })).toBeVisible();
    await expect(page.getByLabel(/^初始化令牌/)).toBeVisible();
    await expectNoHorizontalOverflow(page, 'setup at ' + width + 'px');
  }
});
