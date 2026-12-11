import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { fetchSessionAccount } from '@/lib/api/hooks';
import { applyTokens, clearSession } from '@/lib/auth/session';
import { stubApi } from '../support/api';

const CURRENT_USER = { id: '1', username: 'furion', displayName: 'Administrator', email: null, roles: ['admin'] };

function token(permissions: string[], claims: Record<string, unknown> = {}): string {
  const encoded = Buffer.from(JSON.stringify({ 'furion:permission': permissions, ...claims })).toString('base64url');
  return encoded + '.' + encoded + '.signature';
}

function signInWith(accessToken: string): void {
  applyTokens(
    {
      accessToken,
      refreshToken: 'refresh-token',
      accessTokenExpiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
    },
    'furion-identity',
  );
}

describe('引导探测管理面权限', () => {
  beforeEach(() => {
    clearSession();
    window.localStorage.clear();
    window.sessionStorage.clear();
  });

  afterEach(() => {
    clearSession();
    window.localStorage.clear();
    window.sessionStorage.clear();
  });

  it('令牌声明 plugins.view 但引导请求被 403 时标记管理面阻断', async () => {
    signInWith(token(['*']));
    stubApi([
      { path: '/auth/me', body: CURRENT_USER },
      { path: '/frontend', status: 403, body: { code: 'authentication.forbidden', detail: 'forbidden' } },
    ]);

    const account = await fetchSessionAccount();

    expect(account.permissions).toEqual(['*']);
    expect(account.capabilities.pluginsView).toBe(true);
    expect(account.managingBlocked).toBe(true);
  });

  it('引导请求成功时不标记阻断', async () => {
    signInWith(token(['*']));
    stubApi([
      { path: '/auth/me', body: CURRENT_USER },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
    ]);

    const account = await fetchSessionAccount();

    expect(account.managingBlocked).toBe(false);
  });

  it('令牌没有管理权限时不发起引导探测', async () => {
    signInWith(token([]));
    const requested = stubApi([{ path: '/auth/me', body: CURRENT_USER }]);

    const account = await fetchSessionAccount();

    expect(account.managingBlocked).toBe(false);
    expect(requested.some((url) => url.includes('/frontend'))).toBe(false);
  });

  it('令牌声明强制改密时写入账户状态', async () => {
    signInWith(token(['*'], { 'furion:must_change_password': 'True' }));
    stubApi([
      { path: '/auth/me', body: CURRENT_USER },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
    ]);

    const account = await fetchSessionAccount();

    expect(account.mustChangePassword).toBe(true);
    expect(account.managingBlocked).toBe(false);
  });

  it('当前用户响应的 mustChangePassword 优先于令牌声明', async () => {
    signInWith(token(['*'], { 'furion:must_change_password': 'True' }));
    stubApi([
      { path: '/auth/me', body: { ...CURRENT_USER, mustChangePassword: false } },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
    ]);

    expect((await fetchSessionAccount()).mustChangePassword).toBe(false);

    clearSession();
    window.localStorage.clear();
    signInWith(token(['*']));
    stubApi([
      { path: '/auth/me', body: { ...CURRENT_USER, mustChangePassword: true } },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
    ]);

    expect((await fetchSessionAccount()).mustChangePassword).toBe(true);
  });

  it('未声明强制改密时账户状态为假', async () => {
    signInWith(token(['*']));
    stubApi([
      { path: '/auth/me', body: CURRENT_USER },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
    ]);

    const account = await fetchSessionAccount();

    expect(account.mustChangePassword).toBe(false);
  });
});
