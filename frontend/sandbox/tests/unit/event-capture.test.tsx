import { renderHook, waitFor } from '@testing-library/react';
import { SWRConfig } from 'swr';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useEventCaptureEnabled } from '@/lib/api/hooks';
import { applyTokens, clearSession } from '@/lib/auth/session';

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

function wrapper({ children }: { children: React.ReactNode }) {
  return <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>{children}</SWRConfig>;
}

describe('事件采集开关', () => {
  let requested: string[] = [];
  let entries: unknown[] = [];

  beforeEach(() => {
    requested = [];
    entries = [];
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
        return jsonResponse({ entries, storage: 'file' });
      }),
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    clearSession();
  });

  it('事件响应自带 captureEnabled 时直接采用，不再读配置', async () => {
    const { result } = renderHook(() => useEventCaptureEnabled(false, true), { wrapper });
    expect(result.current).toBe(false);
    expect(requested.some((url) => url.includes('/settings'))).toBe(false);
  });

  it('旧宿主没有该字段时回退到配置检视并识别 false', async () => {
    entries = [{ key: 'Furion:Observability:EventCaptureEnabled', value: 'false', provider: 'Json', isSecret: false }];
    const { result } = renderHook(() => useEventCaptureEnabled(undefined, true), { wrapper });

    await waitFor(() => expect(result.current).toBe(false));
    expect(requested.some((url) => url.includes('/settings'))).toBe(true);
  });

  it('配置里为 true 时返回 true', async () => {
    entries = [{ key: 'Furion:Observability:EventCaptureEnabled', value: 'true', provider: 'Json', isSecret: false }];
    const { result } = renderHook(() => useEventCaptureEnabled(undefined, true), { wrapper });

    await waitFor(() => expect(result.current).toBe(true));
  });

  it('没有 settings.view 权限时不请求配置，结论保持未知', async () => {
    const { result } = renderHook(() => useEventCaptureEnabled(undefined, false), { wrapper });

    expect(result.current).toBeNull();
    expect(requested.some((url) => url.includes('/settings'))).toBe(false);
  });
});
