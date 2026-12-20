import type { ReactNode } from 'react';
import { renderHook } from '@testing-library/react';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { jsonResponse } from '../support/api';

function ActionsWrapper({ children }: { children: ReactNode }) {
  return (
    <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
      <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
        <LayerProvider>{children}</LayerProvider>
      </NextIntlClientProvider>
    </SWRConfig>
  );
}

export function renderTaskActions() {
  return renderHook(() => useTaskActions(), { wrapper: ActionsWrapper });
}

export interface FetchRoute {
  method?: string;
  path: string;
  body: unknown;
  status?: number;
  once?: boolean;
}

export function stubFetchRoutes(routes: FetchRoute[]): string[] {
  const requested: string[] = [];
  const consumed = new Set<number>();
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = init?.method ?? 'GET';
      requested.push(method + ' ' + url);
      const routeIndex = routes.findIndex(
        (candidate, index) =>
          !consumed.has(index) &&
          url.includes(candidate.path) &&
          (candidate.method === undefined || candidate.method === method),
      );
      if (routeIndex < 0) {
        return jsonResponse({ code: 'test.not_found', detail: 'No mock route for ' + method + ' ' + url }, 404);
      }
      const route = routes[routeIndex];
      if (route === undefined) {
        return jsonResponse({ code: 'test.not_found', detail: 'No mock route for ' + method + ' ' + url }, 404);
      }
      if (route.once === true) consumed.add(routeIndex);
      return jsonResponse(route.body, route.status ?? 200);
    }),
  );
  return requested;
}

export const ENABLED_ROW = {
  pluginId: 'demo',
  name: 'Demo',
  version: '1.0.0',
  state: 'enabled' as const,
  source: 'installed' as const,
  slot: 'plugin' as const,
  shape: 'inProcess' as const,
  system: false,
  iconUrl: null,
  publicPath: null,
};

export const ENABLED_DETAIL = {
  identity: {
    pluginId: 'demo',
    name: 'Demo',
    version: '1.0.0',
    state: 'enabled' as const,
    source: 'installed' as const,
    failure: null,
  },
  about: {
    description: null,
    author: null,
    company: null,
    contactEmail: null,
    contactUrl: null,
    license: null,
    repository: null,
    targetFurionVersion: null,
    iconUrl: null,
    homepage: null,
  },
  deployment: {
    shape: 'inProcess',
    slot: 'plugin' as const,
    entry: null,
    system: false,
    hasFrontend: false,
    hasProcess: false,
    targetFrameworks: [],
    sharedContracts: [],
    hostAssemblies: [],
  },
  dependencies: [],
  nugetPackages: {},
  endpoints: [],
  signature: { signed: false, signer: null, fingerprint: null, signedAt: null },
  licensing: null,
};

export function pluginDetailWithState(state: 'installed' | 'enabled' | 'disabled' | 'failed' | 'unknown') {
  return { ...ENABLED_DETAIL, identity: { ...ENABLED_DETAIL.identity, state } };
}

export const EMPTY_LEDGERS: FetchRoute[] = [
  { path: 'plugins/pending-restarts', body: [] },
  { path: 'plugins/pending-cleanup', body: [] },
  { path: 'plugins/cleanup-dead-letters', body: [] },
  { path: 'plugins/residue', body: [] },
];
