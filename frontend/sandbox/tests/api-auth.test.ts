import { renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useAuthProviders, useBootstrap } from '@/lib/api/hooks';
import { applyTokens, clearSession } from '@/lib/auth/session';

const bootstrap = {
  apiPrefix: '/furion/',
  brainVersion: '6.0.0',
  plugins: [
    {
      pluginId: 'furion-sandbox',
      version: '6.0.0',
      name: 'Furion Sandbox',
      description: null,
      assetsBase: '/furion/furion-sandbox/',
      frontend: { path: '', entry: 'index.html', icon: null, basePath: null, cachePolicy: null },
    },
  ],
};

const providers = [{ pluginId: 'furion-identity', displayName: 'Identity', supportsChallenge: false }];

function jsonResponse(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  });
}

function requestUrl(input: RequestInfo | URL): string {
  if (typeof input === 'string') return input;
  if (input instanceof URL) return input.toString();
  return input.url;
}

describe('控制台请求的认证头', () => {
  let authorization: string[] = [];

  beforeEach(() => {
    authorization = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = requestUrl(input);
        const header = new Headers(init?.headers).get('authorization');
        authorization.push(`${url}|${header ?? ''}`);
        return jsonResponse(url.includes('/frontend') ? bootstrap : providers);
      }),
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    clearSession();
  });

  it('已登录时引导端点带 Bearer 令牌', async () => {
    applyTokens(
      {
        accessToken: 'access-token',
        refreshToken: 'refresh-token',
        accessTokenExpiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
      },
      'furion-identity',
    );

    const { result } = renderHook(() => useBootstrap());

    await waitFor(() => expect(result.current.data).toBeDefined());
    expect(authorization.some((entry) => entry.includes('/frontend') && entry.endsWith('|Bearer access-token'))).toBe(
      true,
    );
  });

  it('匿名端点不带令牌', async () => {
    applyTokens(
      {
        accessToken: 'access-token',
        refreshToken: 'refresh-token',
        accessTokenExpiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
      },
      'furion-identity',
    );

    const { result } = renderHook(() => useAuthProviders());

    await waitFor(() => expect(result.current.data).toHaveLength(1));
    expect(authorization.some((entry) => entry.includes('/auth/providers') && entry.endsWith('|'))).toBe(true);
  });

  it('未登录时禁用引导请求，避免匿名访问需要权限的 /frontend', () => {
    const { result } = renderHook(() => useBootstrap({ enabled: false }));

    expect(result.current.data).toBeUndefined();
    expect(authorization).toEqual([]);
  });
});
