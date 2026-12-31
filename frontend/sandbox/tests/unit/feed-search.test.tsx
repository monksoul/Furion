import { renderHook, waitFor } from '@testing-library/react';
import { SWRConfig } from 'swr';
import type { ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { applyTestTokens, resetConsoleSession } from '../support/render';
import { useFeedSearch } from '@/lib/api/queries/feeds';
import { jsonResponse } from '../support/api';

function wrapper({ children }: { children: ReactNode }) {
  return <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>{children}</SWRConfig>;
}

const PACKAGE = {
  sourceId: 'src-1',
  sourceName: 'Local',
  pluginId: 'demo',
  name: 'Demo',
  description: null,
  author: null,
  license: null,
  tags: [],
  latestVersion: '1.0.0',
  versions: [],
  iconUrl: null,
  homepage: null,
  company: null,
  repository: null,
  hasIcon: false,
  installed: false,
  installedVersion: null,
  upgradeAvailable: false,
};

function stubSearch(failSource: string | null, failQuery: string | null): void {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const url = new URL(
        typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url,
        'http://localhost',
      );
      const sourceId = url.searchParams.get('sourceId');
      const query = url.searchParams.get('q');
      if ((failSource !== null && sourceId === failSource) || (failQuery !== null && query === failQuery)) {
        return jsonResponse(
          { code: 'plugin.feed.unreachable', detail: 'The plugin package source is unreachable.' },
          503,
        );
      }
      return jsonResponse([PACKAGE]);
    }),
  );
}

beforeEach(() => {
  applyTestTokens();
});

afterEach(() => {
  vi.unstubAllGlobals();
  resetConsoleSession();
});

describe('插件源搜索状态', () => {
  it('切换源失败时不保留上一个源的结果', async () => {
    stubSearch('bad-source', null);
    const { result, rerender } = renderHook(
      ({ sourceId }: { sourceId: string | null }) => useFeedSearch('', sourceId, true),
      { initialProps: { sourceId: null as string | null }, wrapper },
    );

    await waitFor(() => expect(result.current.data).toHaveLength(1));

    rerender({ sourceId: 'bad-source' });
    expect(result.current.data).toBeUndefined();

    await waitFor(() => expect(result.current.error?.code).toBe('plugin.feed.unreachable'));
    expect(result.current.data).toBeUndefined();
    expect(result.current.isLoading).toBe(false);
  });

  it('同一源搜索失败时也不显示旧结果', async () => {
    stubSearch(null, 'broken');
    const { result, rerender } = renderHook(({ q }: { q: string }) => useFeedSearch(q, 'src-1', true), {
      initialProps: { q: '' },
      wrapper,
    });

    await waitFor(() => expect(result.current.data).toHaveLength(1));

    rerender({ q: 'broken' });
    await waitFor(() => expect(result.current.error?.code).toBe('plugin.feed.unreachable'));
    expect(result.current.data).toBeUndefined();
  });
});
