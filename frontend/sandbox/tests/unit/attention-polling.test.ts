import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useCleanupDeadLetters, usePendingCleanup, usePendingRestarts, useResidue } from '@/lib/api/hooks';
import { applyTokens } from '@/lib/auth/session';

function jsonResponse(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  });
}

describe('台账面自动复核', () => {
  beforeEach(() => {
    vi.useFakeTimers();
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
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('待清理队列非空时自动复核并在清空后停止轮询', async () => {
    let pendingCleanup: unknown[] = [{ pluginId: 'demo-plugin' }];
    const fetchMock = vi.fn(async () => jsonResponse(pendingCleanup));
    vi.stubGlobal('fetch', fetchMock);

    const { result } = renderHook(() => usePendingCleanup());
    await act(async () => {
      await vi.advanceTimersByTimeAsync(50);
    });
    expect(result.current.data).toHaveLength(1);
    expect(fetchMock).toHaveBeenCalledTimes(1);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);

    pendingCleanup = [];
    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000);
    });
    expect(result.current.data).toEqual([]);
    const callsAfterClear = fetchMock.mock.calls.length;

    await act(async () => {
      await vi.advanceTimersByTimeAsync(15_000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(callsAfterClear);
  });

  it('待重启仅在存在后台清理可移除条目时轮询', async () => {
    let restarts: unknown[] = [{ pluginId: 'contract-plugin', version: '2.0.0', reason: 'contract' }];
    const fetchMock = vi.fn(async () => jsonResponse(restarts));
    vi.stubGlobal('fetch', fetchMock);

    const { result } = renderHook(() => usePendingRestarts());
    await act(async () => {
      await vi.advanceTimersByTimeAsync(50);
    });
    expect(result.current.data).toEqual(restarts);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(15_000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);

    restarts = [
      { pluginId: 'contract-plugin', version: '2.0.0', reason: 'contract' },
      { pluginId: 'unloaded-plugin', version: '1.0.0', reason: 'unload' },
    ];
    await act(async () => {
      await result.current.mutate();
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(3);

    restarts = [{ pluginId: 'contract-plugin', version: '2.0.0', reason: 'contract' }];
    await act(async () => {
      await vi.advanceTimersByTimeAsync(5000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(4);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(15_000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(4);
  });

  it('残留报告与清理死信不自行变化，不触发轮询', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.includes('/plugins/cleanup-dead-letters')) {
        return jsonResponse([{ pluginId: 'blocked-plugin', attempts: 3 }]);
      }
      return jsonResponse([{ pluginId: 'demo-plugin', status: 'leak-suspected' }]);
    });
    vi.stubGlobal('fetch', fetchMock);

    renderHook(() => useResidue());
    renderHook(() => useCleanupDeadLetters());
    await act(async () => {
      await vi.advanceTimersByTimeAsync(50);
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(15_000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });
});
