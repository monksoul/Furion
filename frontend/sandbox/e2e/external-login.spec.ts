import { expect, test } from '@playwright/test';
import { mockAccessToken, mockConsole } from './support/fixtures';

test('跳转式认证方式经外部回调用一次性完成码完成登录', async ({ page }) => {
  await mockConsole(page, { authenticated: false });
  await page.route('**/furion/auth/providers', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([{ pluginId: 'acme-sso', displayName: 'Acme SSO', supportsChallenge: true }]),
    });
  });

  let challengePath = '';
  let challengeReturnTo = '';
  await page.route('**/furion/auth/acme-sso/challenge*', async (route) => {
    const challengeUrl = new URL(route.request().url());
    challengePath = challengeUrl.pathname;
    challengeReturnTo = challengeUrl.searchParams.get('returnTo') ?? '';
    const callback = new URL(challengeReturnTo, challengeUrl.origin);
    callback.searchParams.set('provider', 'acme-sso');
    callback.searchParams.set('code', 'e2e-code');
    await route.fulfill({
      status: 302,
      headers: { Location: callback.pathname + callback.search },
    });
  });

  let exchangeBody = '';
  await page.route('**/furion/auth/acme-sso/exchange', async (route) => {
    exchangeBody = route.request().postData() ?? '';
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        tokens: {
          accessToken: mockAccessToken(),
          refreshToken: 'mock-refresh',
          accessTokenExpiresAtUtc: '2026-12-31T00:00:00Z',
        },
        username: 'furion',
        displayName: 'Furion Admin',
        roles: ['admin'],
      }),
    });
  });
  await page.route('**/furion/auth/acme-sso/refresh', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        accessToken: mockAccessToken(),
        refreshToken: 'mock-refresh',
        accessTokenExpiresAtUtc: '2026-12-31T00:00:00Z',
      }),
    });
  });

  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: '登录控制台' })).toBeVisible();
  await expect(page.getByRole('textbox', { name: /^用户名/ })).toHaveCount(0);
  await page.getByRole('button', { name: '使用 Acme SSO 登录' }).click();

  await expect(page).toHaveURL(/\/zh-CN\/overview\/$/);
  await expect(page.getByRole('heading', { name: '总览', level: 1 })).toBeVisible();
  expect(challengePath).toBe('/furion/auth/acme-sso/challenge');
  expect(challengeReturnTo).toContain('/furion/zh-CN/login-callback/');
  expect(exchangeBody).toBe(JSON.stringify({ code: 'e2e-code' }));
});
