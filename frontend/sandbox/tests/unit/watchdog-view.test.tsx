import type { ReactNode } from 'react';
import { render, screen } from '@testing-library/react';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { WatchdogView } from '@/components/observe/WatchdogView';
import { formatDuration } from '@/lib/format';
import { applyTestTokens, resetConsoleSession } from '../support/render';
import { stubApi } from '../support/api';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

function renderObserve(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

const WATCHDOG = {
  timeouts: [
    {
      pluginId: 'demo',
      phase: 'activate',
      timeoutMs: 1500,
      elapsedMs: 2100,
      disposition: 'canceled',
      resourcesReleased: true,
      timestampUtc: '2026-01-02T03:04:05Z',
    },
  ],
  guards: [
    {
      pluginId: 'demo',
      phase: 'activate',
      scope: 'plugin:demo',
      startedAtUtc: '2026-01-02T03:04:05Z',
      deadlineUtc: '2026-01-02T03:04:07Z',
    },
  ],
};

describe('看门狗明细视图', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('展示超时记录与执行中守卫明细', async () => {
    const requested = stubApi([{ path: '/observability/watchdog', body: WATCHDOG }]);
    renderObserve(<WatchdogView locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.observe.watchdogTimeoutsTitle })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.observe.watchdogGuardsTitle })).toBeInTheDocument();
    expect(screen.getByText(formatDuration(1500, 'zh-CN'))).toBeInTheDocument();
    expect(screen.getByText('plugin:demo')).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.watchdogScopeHint)).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/observability/watchdog') && url.includes('limit=100'))).toBe(true);
  });

  it('空数据给出独立空态，不冒充错误', async () => {
    stubApi([{ path: '/observability/watchdog', body: { timeouts: [], guards: [] } }]);
    renderObserve(<WatchdogView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.watchdogEmpty)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.watchdogEmptyDescription)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.observe.watchdogUnsupportedTitle)).toBeNull();
  });

  it('旧宿主 404 给出接口不可用独立态', async () => {
    stubApi([{ path: '/observability/watchdog', status: 404, body: { code: 'not_found' } }]);
    renderObserve(<WatchdogView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.watchdogUnsupportedTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.watchdogUnsupportedDescription)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.observe.watchdogEmpty)).toBeNull();
  });

  it('按插件与条数过滤请求看门狗明细', async () => {
    queryState.params = new URLSearchParams('plugin=demo&limit=50');
    const requested = stubApi([{ path: '/observability/watchdog', body: WATCHDOG }]);
    renderObserve(<WatchdogView locale="zh-CN" />);

    await screen.findByRole('heading', { name: zhCN.observe.watchdogTimeoutsTitle });
    expect(
      requested.some(
        (url) => url.includes('/observability/watchdog') && url.includes('pluginId=demo') && url.includes('limit=50'),
      ),
    ).toBe(true);
  });
});
