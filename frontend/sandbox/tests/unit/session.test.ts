import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  accessTokenNeedsRefresh,
  applyTokens,
  clearSession,
  expireSession,
  getAccessToken,
  getRefreshTokenExpiresAt,
  hasRefreshToken,
  renewAccessToken,
} from '@/lib/auth/session';
import { SESSION_KEYS } from '@/lib/constants';

const future = new Date(Date.now() + 3_600_000).toISOString();

function tokenResponse(): Response {
  return new Response(
    JSON.stringify({
      accessToken: 'new-access',
      refreshToken: 'new-refresh',
      accessTokenExpiresAtUtc: future,
      refreshTokenExpiresAtUtc: null,
    }),
    { status: 200, headers: { 'content-type': 'application/json' } },
  );
}

describe('会话令牌', () => {
  afterEach(() => {
    clearSession();
    window.localStorage.clear();
    window.sessionStorage.clear();
    vi.unstubAllGlobals();
  });

  it('保留刷新令牌到期时间并在本地存储中持久化', () => {
    applyTokens(
      {
        accessToken: 'access',
        refreshToken: 'refresh',
        accessTokenExpiresAtUtc: future,
        refreshTokenExpiresAtUtc: '2026-12-31T00:00:00Z',
      },
      'furion-identity',
      true,
    );

    expect(getAccessToken()).toBe('access');
    expect(hasRefreshToken()).toBe(true);
    expect(getRefreshTokenExpiresAt()).toBe('2026-12-31T00:00:00Z');
    expect(window.localStorage.getItem(SESSION_KEYS.refreshTokenExpiresAt)).toBe('2026-12-31T00:00:00Z');
    expect(window.sessionStorage.getItem(SESSION_KEYS.refreshToken)).toBeNull();
  });

  it('不记住登录时只写入会话存储', () => {
    applyTokens(
      {
        accessToken: 'access',
        refreshToken: 'refresh',
        accessTokenExpiresAtUtc: future,
        refreshTokenExpiresAtUtc: '2026-12-31T00:00:00Z',
      },
      'furion-identity',
      false,
    );

    expect(hasRefreshToken()).toBe(true);
    expect(window.localStorage.getItem(SESSION_KEYS.refreshToken)).toBeNull();
    expect(window.localStorage.getItem(SESSION_KEYS.provider)).toBeNull();
    expect(window.sessionStorage.getItem(SESSION_KEYS.refreshToken)).toBe('refresh');
    expect(window.sessionStorage.getItem(SESSION_KEYS.provider)).toBe('furion-identity');
  });

  it('不记住登录时刷新令牌仍写回会话存储', async () => {
    applyTokens(
      {
        accessToken: 'access',
        refreshToken: 'refresh',
        accessTokenExpiresAtUtc: future,
        refreshTokenExpiresAtUtc: null,
      },
      'furion-identity',
      false,
    );
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => tokenResponse()),
    );

    await expect(renewAccessToken(true)).resolves.toBe('renewed');

    expect(window.localStorage.getItem(SESSION_KEYS.refreshToken)).toBeNull();
    expect(window.sessionStorage.getItem(SESSION_KEYS.refreshToken)).toBe('new-refresh');
  });

  it('会话过期写入一次性提示并清空本地会话', () => {
    applyTokens({ accessToken: 'access', refreshToken: 'refresh', accessTokenExpiresAtUtc: future }, 'furion-identity');

    expireSession();

    expect(window.sessionStorage.getItem(SESSION_KEYS.flash)).toBe('auth.sessionExpired');
    expect(hasRefreshToken()).toBe(false);
  });

  it('宿主不公开刷新到期时间时保留 null，不伪造值', () => {
    applyTokens({
      accessToken: 'access',
      refreshToken: 'refresh',
      accessTokenExpiresAtUtc: future,
      refreshTokenExpiresAtUtc: null,
    });

    expect(getRefreshTokenExpiresAt()).toBeNull();
    expect(window.localStorage.getItem(SESSION_KEYS.refreshTokenExpiresAt)).toBeNull();
  });

  it('缺少可选字段的旧响应同样可用', () => {
    applyTokens({ accessToken: 'access', refreshToken: 'refresh', accessTokenExpiresAtUtc: future });

    expect(getRefreshTokenExpiresAt()).toBeNull();
    expect(accessTokenNeedsRefresh()).toBe(false);
  });

  it('清除会话时一并清掉刷新到期时间', () => {
    applyTokens(
      {
        accessToken: 'access',
        refreshToken: 'refresh',
        accessTokenExpiresAtUtc: future,
        refreshTokenExpiresAtUtc: '2026-12-31T00:00:00Z',
      },
      'provider',
    );

    clearSession();

    expect(getAccessToken()).toBeNull();
    expect(hasRefreshToken()).toBe(false);
    expect(getRefreshTokenExpiresAt()).toBeNull();
    expect(window.localStorage.getItem(SESSION_KEYS.provider)).toBeNull();
  });

  it('刷新网络失败时保留会话并返回 transient', async () => {
    applyTokens({ accessToken: 'access', refreshToken: 'refresh', accessTokenExpiresAtUtc: future }, 'furion-identity');
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        throw new TypeError('network down');
      }),
    );

    await expect(renewAccessToken(true)).resolves.toBe('transient');

    expect(hasRefreshToken()).toBe(true);
    expect(getAccessToken()).toBe('access');
  });

  it('刷新令牌被拒时清除会话并返回 rejected', async () => {
    applyTokens({ accessToken: 'access', refreshToken: 'refresh', accessTokenExpiresAtUtc: future }, 'furion-identity');
    vi.stubGlobal(
      'fetch',
      vi.fn(
        async () =>
          new Response('{}', {
            status: 401,
            headers: { 'content-type': 'application/json' },
          }),
      ),
    );

    await expect(renewAccessToken(true)).resolves.toBe('rejected');

    expect(hasRefreshToken()).toBe(false);
    expect(getAccessToken()).toBeNull();
  });

  it('刷新令牌已被其他标签页轮换时用新令牌重试而不是清会话', async () => {
    applyTokens(
      { accessToken: 'access', refreshToken: 'stale-refresh', accessTokenExpiresAtUtc: future },
      'furion-identity',
    );
    const fetchMock = vi.fn(async (_input: RequestInfo | URL, init?: RequestInit) => {
      const body = JSON.parse(String(init?.body ?? '{}')) as { refreshToken?: string };
      if (body.refreshToken === 'stale-refresh') {
        window.localStorage.setItem(SESSION_KEYS.refreshToken, 'rotated-refresh');
        return new Response('{}', { status: 401, headers: { 'content-type': 'application/json' } });
      }

      return tokenResponse();
    });
    vi.stubGlobal('fetch', fetchMock);

    await expect(renewAccessToken(true)).resolves.toBe('renewed');

    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(window.localStorage.getItem(SESSION_KEYS.refreshToken)).toBe('new-refresh');
  });
});
