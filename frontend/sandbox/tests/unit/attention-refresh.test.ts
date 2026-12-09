import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  refreshAttentionSurfaces,
  scheduleSurfaceRefresh,
  usePendingCleanup,
  usePendingRestarts,
  useResidue,
} from '@/lib/api/hooks';
import { applyTokens } from '@/lib/auth/session';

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

describe('待处理面板刷新', () => {
  let pendingRestarts: unknown[] = [];
  let requested: string[] = [];

  beforeEach(() => {
    pendingRestarts = [];
    requested = [];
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
        const url = requestUrl(input);
        requested.push(url);
        if (url.includes('/plugins/pending-restarts')) return jsonResponse(pendingRestarts);
        if (url.includes('/plugins/pending-cleanup')) return jsonResponse([]);
        if (url.includes('/plugins/residue')) return jsonResponse([]);
        return jsonResponse([]);
      }),
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('升级返回待重启条目后待重启面板当场刷新', async () => {
    const { result } = renderHook(() => usePendingRestarts());
    await waitFor(() => expect(result.current.data).toEqual([]));

    pendingRestarts = [{ pluginId: 'furion-sandbox', version: '2.0.0', reason: 'upgrade' }];

    await act(async () => {
      refreshAttentionSurfaces();
    });

    await waitFor(() => expect(result.current.data).toHaveLength(1));
    expect(result.current.data?.[0]?.reason).toBe('upgrade');
  });

  it('同时刷新待清理与残留两个面', async () => {
    renderHook(() => usePendingCleanup());
    renderHook(() => useResidue());
    await waitFor(() => expect(requested.filter((url) => url.includes('/plugins/pending-cleanup'))).toHaveLength(1));
    await waitFor(() => expect(requested.filter((url) => url.includes('/plugins/residue'))).toHaveLength(1));
    requested = [];

    await act(async () => {
      refreshAttentionSurfaces();
    });

    await waitFor(() => expect(requested.some((url) => url.includes('/plugins/pending-cleanup'))).toBe(true));
    await waitFor(() => expect(requested.some((url) => url.includes('/plugins/residue'))).toBe(true));
  });

  it('生命周期动作后按延迟时点继续刷新，等后台落账', async () => {
    const { result } = renderHook(() => usePendingRestarts());
    await waitFor(() => expect(result.current.data).toEqual([]));

    pendingRestarts = [{ pluginId: 'demo', version: '1.0.0', reason: 'unload' }];
    requested = [];
    scheduleSurfaceRefresh();
    expect(requested).toHaveLength(0);

    await waitFor(() => expect(requested.some((url) => url.includes('/plugins/pending-restarts'))).toBe(true), {
      timeout: 2000,
    });
    await waitFor(() => expect(result.current.data).toHaveLength(1));
  });

  it('重新挂载待处理 hooks 时强制取最新数据', async () => {
    const first = renderHook(() => usePendingRestarts());
    await waitFor(() => expect(first.result.current.data).toEqual([]));
    first.unmount();

    pendingRestarts = [{ pluginId: 'demo', version: '2.0.0', reason: 'upgrade' }];
    const second = renderHook(() => usePendingRestarts());

    await waitFor(() => expect(second.result.current.data).toHaveLength(1));
  });
});
