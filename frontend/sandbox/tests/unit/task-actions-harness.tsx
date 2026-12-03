import type { ReactNode } from 'react';
import { renderHook } from '@testing-library/react';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { jsonResponse } from '../support/api';

/** 任务动作 hook 的 Provider 包装：双语、图层与独立 SWR 缓存。 */
function ActionsWrapper({ children }: { children: ReactNode }) {
  return (
    <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
      <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
        <LayerProvider>{children}</LayerProvider>
      </NextIntlClientProvider>
    </SWRConfig>
  );
}

/** 渲染任务动作 hook。 */
export function renderTaskActions() {
  return renderHook(() => useTaskActions(), { wrapper: ActionsWrapper });
}

/** 一条按请求方法与 URL 子串匹配的模拟响应。 */
export interface FetchRoute {
  /** 请求方法；省略时匹配任意方法。 */
  method?: string;
  /** URL 子串。 */
  path: string;
  /** 响应体。 */
  body: unknown;
  /** 响应状态码，默认 200。 */
  status?: number;
  /** 只匹配一次；之后继续尝试后续路由。 */
  once?: boolean;
}

/**
 * 用“方法 + URL 子串”匹配替换 fetch，返回实际请求列表。
 *
 * 需要区分同一路径的读写时使用；更具体的路径必须排在更宽泛的路径之前。
 */
export function stubFetchRoutes(routes: FetchRoute[]): string[] {
  const requested: string[] = [];
  const consumed = new Set<number>();
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = init?.method ?? 'GET';
      requested.push(method + ' ' + url);
      const routeIndex = routes.findIndex((candidate, index) => !consumed.has(index) && url.includes(candidate.path) && (candidate.method === undefined || candidate.method === method));
      if (routeIndex < 0) {
        return jsonResponse({ code: 'test.not_found', detail: 'No mock route for ' + method + ' ' + url }, 404);
      }
      const route = routes[routeIndex];
      if (route === undefined) {
        return jsonResponse({ code: 'test.not_found', detail: 'No mock route for ' + method + ' ' + url }, 404);
      }
      if (route.once === true) consumed.add(routeIndex);
      return jsonResponse(route.body, route.status ?? 200);
    })
  );
  return requested;
}

/** 插件列表行（已启用）。 */
export const ENABLED_ROW = {  pluginId: 'demo',
  name: 'Demo',
  version: '1.0.0',
  state: 'enabled' as const,
  source: 'installed' as const,
  slot: 'plugin' as const,
  system: false,
  iconUrl: null,
  publicPath: null
};

/** 启用状态下的插件详情。 */
export const ENABLED_DETAIL = {
  identity: { pluginId: 'demo', name: 'Demo', version: '1.0.0', state: 'enabled' as const, source: 'installed' as const, failure: null },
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
    homepage: null
  },
  deployment: {
    shape: 'plugin',
    slot: 'plugin' as const,
    entry: null,
    system: false,
    hasFrontend: false,
    hasProcess: false,
    targetFrameworks: [],
    sharedContracts: []
  },
  dependencies: [],
  nugetPackages: {},
  endpoints: [],
  signature: { signed: false, signer: null, fingerprint: null, signedAt: null },
  licensing: null
};

/** 指定插件状态的详情，用于回执判定。 */
export function pluginDetailWithState(state: 'installed' | 'enabled' | 'disabled' | 'failed' | 'unknown') {
  return { ...ENABLED_DETAIL, identity: { ...ENABLED_DETAIL.identity, state } };
}

/** 空待处理台账的响应集合；回执判定需要这几个端点。 */
export const EMPTY_LEDGERS: FetchRoute[] = [
  { path: 'plugins/pending-restarts', body: [] },
  { path: 'plugins/pending-cleanup', body: [] },
  { path: 'plugins/cleanup-dead-letters', body: [] },
  { path: 'plugins/residue', body: [] }
];
