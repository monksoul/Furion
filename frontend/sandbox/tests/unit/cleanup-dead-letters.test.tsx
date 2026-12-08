import { act, render, renderHook, screen, waitFor } from '@testing-library/react';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginsAttentionView } from '@/components/plugins/PluginsAttentionView';
import { isCleanupDeadLettersUnavailable, useCleanupDeadLetters } from '@/lib/api/hooks';
import { applyTokens, clearSession } from '@/lib/auth/session';
import { ApiError } from '@/lib/errors';

function requestUrl(input: RequestInfo | URL): string {
  if (typeof input === 'string') return input;
  if (input instanceof URL) return input.toString();
  return input.url;
}

function wrapper({ children }: { children: React.ReactNode }) {
  return <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>{children}</SWRConfig>;
}

describe('弃弃理理的死信', () => {
  let requested: string[] = [];
  let status = 200;
  let body: unknown = [];

  beforeEach(() => {
    requested = [];
    status = 200;
    body = [];
    applyTokens(
      {
        accessToken: 'access-token',
        refreshToken: 'refresh-token',
        accessTokenExpiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
      },
      'furion-identity',
    );
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        requested.push(requestUrl(input));
        return new Response(JSON.stringify(body), {
          status,
          headers: { 'content-type': 'application/json' },
        });
      }),
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    clearSession();
  });

  it('解析 pluginId 与 attempts', async () => {
    body = [
      { pluginId: 'ghost-plugin', attempts: 3 },
      { pluginId: 'legacy-plugin', attempts: 1 },
    ];
    const { result } = renderHook(() => useCleanupDeadLetters(), { wrapper });

    await waitFor(() => expect(result.current.data).toHaveLength(2));
    expect(result.current.data?.[0]).toEqual({ pluginId: 'ghost-plugin', attempts: 3 });
    expect(requested.some((url) => url.includes('/plugins/cleanup-dead-letters'))).toBe(true);
  });

  it('旧宿主返回 404 时视为端点不可用而不是可重试错误', async () => {
    status = 404;
    body = { code: 'not_found', detail: 'The endpoint does not exist.' };
    const { result } = renderHook(() => useCleanupDeadLetters(), { wrapper });

    await waitFor(() => expect(result.current.error).toBeInstanceOf(ApiError));
    expect((result.current.error as ApiError).status).toBe(404);
    expect(isCleanupDeadLettersUnavailable(result.current.error)).toBe(true);
    expect(result.current.data).toBeUndefined();
  });

  it('403 是权限异常，不视为端点缺失', async () => {
    status = 403;
    body = { code: 'forbidden' };
    const { result } = renderHook(() => useCleanupDeadLetters(), { wrapper });

    await waitFor(() => expect(result.current.error).toBeInstanceOf(ApiError));
    expect((result.current.error as ApiError).status).toBe(403);
    expect(isCleanupDeadLettersUnavailable(result.current.error)).toBe(false);
  });

  it('500 不视为不可用，交给统一错误映射与重试策略', async () => {
    status = 500;
    body = { code: 'server_error' };
    const { result } = renderHook(() => useCleanupDeadLetters(), { wrapper });

    await waitFor(() => expect(result.current.error).toBeInstanceOf(ApiError));
    expect((result.current.error as ApiError).status).toBe(500);
    expect(isCleanupDeadLettersUnavailable(result.current.error)).toBe(false);
  });

  it('缺少 plugins.view 时不发请求', () => {
    renderHook(() => useCleanupDeadLetters(false), { wrapper });

    expect(requested).toHaveLength(0);
  });
});

describe('待处理页的死信面板', () => {
  beforeEach(() => {
    applyTokens(
      {
        accessToken: 'access-token',
        refreshToken: 'refresh-token',
        accessTokenExpiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
      },
      'furion-identity',
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    clearSession();
  });

  it('旧宿主 404 时整块隐藏，不显示错误也不留下空壳', async () => {
    let resolveDeadLetters: ((response: Response) => void) | undefined;
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = requestUrl(input);
        if (url.includes('/plugins/cleanup-dead-letters')) {
          return new Promise<Response>((resolve) => {
            resolveDeadLetters = resolve;
          });
        }
        return Promise.resolve(
          new Response(JSON.stringify([]), {
            status: 200,
            headers: { 'content-type': 'application/json' },
          }),
        );
      }),
    );

    render(
      <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
        <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
          <PluginsAttentionView locale="zh-CN" />
        </SWRConfig>
      </NextIntlClientProvider>,
    );

    await waitFor(() => expect(resolveDeadLetters).toBeDefined());
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.deadLetters })).toBeInTheDocument();

    await act(async () => {
      resolveDeadLetters?.(
        new Response(JSON.stringify({ code: 'not_found' }), {
          status: 404,
          headers: { 'content-type': 'application/json' },
        }),
      );
    });

    await waitFor(() =>
      expect(screen.queryByRole('heading', { name: zhCN.plugins.attention.deadLetters })).not.toBeInTheDocument(),
    );
    expect(screen.queryByText('目标不存在，可能已被卸载或删除。')).not.toBeInTheDocument();
  });

  it('403 时展示权限错误而不是隐藏整块面板', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = requestUrl(input);
        if (url.includes('/plugins/cleanup-dead-letters')) {
          return Promise.resolve(
            new Response(JSON.stringify({ code: 'forbidden' }), {
              status: 403,
              headers: { 'content-type': 'application/json' },
            }),
          );
        }
        return Promise.resolve(
          new Response(JSON.stringify([]), {
            status: 200,
            headers: { 'content-type': 'application/json' },
          }),
        );
      }),
    );

    render(
      <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
        <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
          <PluginsAttentionView locale="zh-CN" />
        </SWRConfig>
      </NextIntlClientProvider>,
    );

    await waitFor(() => expect(screen.getByText('缺少执行此操作的权限。')).toBeInTheDocument());
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.deadLetters })).toBeInTheDocument();
  });
});
