import type { ReactNode } from 'react';
import { renderHook, waitFor } from '@testing-library/react';
import { SWRConfig } from 'swr';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useAttention } from '@/hooks/use-attention';
import { applyTokens, clearSession } from '@/lib/auth/session';

/** 构造 JSON 响应。 */
function jsonResponse(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' }
  });
}

/** 读取请求地址。 */
function requestUrl(input: RequestInfo | URL): string {
  if (typeof input === 'string') return input;
  if (input instanceof URL) return input.toString();
  return input.url;
}

/** 只提供 SWR 缓存的 Hook 包装；本 hook 不依赖文案与主题。 */
function wrapper({ children }: { children: ReactNode }) {
  return (
    <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
      {children}
    </SWRConfig>
  );
}

describe('待处理队列口径', () => {
  beforeEach(() => {
    applyTokens(
      {
        accessToken: 'access-token',
        refreshToken: 'refresh-token',
        accessTokenExpiresAtUtc: new Date(Date.now() + 3_600_000).toISOString()
      },
      'furion-identity'
    );
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const url = requestUrl(input);
      if (url.includes('/plugins/pending-restarts')) return jsonResponse([]);
      if (url.includes('/plugins/pending-cleanup')) return jsonResponse([]);
      if (url.includes('/plugins/cleanup-dead-letters')) return jsonResponse([{ pluginId: 'ghost', attempts: 10 }]);
      if (url.includes('/plugins/residue')) return jsonResponse([]);
      if (url.includes('/health/plugins')) return jsonResponse({ items: [] });
      return jsonResponse([]);
    }));
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    clearSession();
  });

  it('放弃清理的死信计入待处理队列', async () => {
    const { result } = renderHook(() => useAttention({ plugins: true, health: true }), { wrapper });

    await waitFor(() => expect(result.current.isLoading).toBe(false));

    expect(result.current.count).toBe(1);
    expect(result.current.items[0]).toMatchObject({ kind: 'cleanup-blocked', pluginId: 'ghost', severity: 1 });
    expect(result.current.errors).toHaveLength(0);
  });
});
