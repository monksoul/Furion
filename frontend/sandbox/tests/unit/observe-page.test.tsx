import type { ReactNode } from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { ObserveView } from '@/components/observe/ObserveView';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';
import { OBSERVE_LOGS_WINDOW_ID } from '@/lib/app-window';
import { usePreferences } from '@/stores/preferences';
import { useAppWindows } from '@/stores/app-windows';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

vi.mock('next/dynamic', () => ({ default: () => () => null }));

const NOW_UTC = '2026-01-02T03:04:05Z';

const EVENTS = { items: [], total: 0, page: 1, pageSize: 20, plugins: [], captureEnabled: true };
const LOGS = { items: [], total: 0, page: 1, pageSize: 20 };
const DISCOVERY = { summary: { total: 0, active: 0, superseded: 0, failed: 0, generatedAtUtc: NOW_UTC }, items: [] };
const METRICS = {
  eventDelivery: { published: 0, delivered: 0, failed: 0, canceled: 0, handlers: 0, partitions: 0 },
  buffers: { events: 0, logs: 0 },
  watchdog: { timeouts: 0, activeGuards: 0 },
};
function observeApi(): string[] {
  return stubApi([
    { path: '/observability/events', body: EVENTS },
    { path: '/observability/logs', body: LOGS },
    { path: '/observability/discovery', body: DISCOVERY },
    { path: '/observability/metrics', body: METRICS },
  ]);
}

function renderObserve(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

describe('观测工作区', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams();
    window.history.replaceState({}, '', '/zh-CN/observe/');
    usePreferences.setState({ windowMode: false });
    useAppWindows.getState().closeAll();
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    usePreferences.setState({ windowMode: false });
    useAppWindows.getState().closeAll();
  });

  it('切换视图保留筛选条件并清掉页码', async () => {
    queryState.params = new URLSearchParams('view=logs&level=warning&plugin=demo&page=3');
    window.history.replaceState({}, '', '/zh-CN/observe/?view=logs&level=warning&plugin=demo&page=3');
    observeApi();
    renderObserve(<ObserveView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('radio', { name: zhCN.observe.eventsView }));
    await waitFor(() => expect(window.location.search).toContain('view=events'));
    expect(window.location.search).toContain('level=warning');
    expect(window.location.search).toContain('plugin=demo');
    expect(window.location.search).not.toContain('page=');
  });

  it('未知视图回退到事件并给出统一提示', async () => {
    queryState.params = new URLSearchParams('view=unknown');
    observeApi();
    renderObserve(<ObserveView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.common.noticeUnknownView)).toBeInTheDocument();
    expect(screen.getByText(zhCN.common.noticeUnknownViewDescription)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.observe.noEvents)).toBeInTheDocument();
  });

  it('深链到发现视图时页头说明与内容都跟随视图', async () => {
    queryState.params = new URLSearchParams('view=discovery');
    observeApi();
    renderObserve(<ObserveView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.discoveryDescription)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.observe.noDiscovery)).toBeInTheDocument();
  });

  it('多窗视图下日志视图显示在应用中打开，点击后打开日志窗口', async () => {
    queryState.params = new URLSearchParams('view=logs');
    usePreferences.setState({ windowMode: true });
    observeApi();
    renderObserve(<ObserveView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.plugins.actions.openInApp }));
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual([OBSERVE_LOGS_WINDOW_ID]);
    expect(useAppWindows.getState().windows[0]?.name).toBe(zhCN.observe.logsView);
  });

  it('多窗视图关闭时日志视图不显示在应用中打开', async () => {
    queryState.params = new URLSearchParams('view=logs');
    observeApi();
    renderObserve(<ObserveView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.noLogs)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.openInApp })).toBeNull();
  });

  it('没有 observability.view 时显示无权限说明且不发起请求', async () => {
    signIn({ observabilityView: false });
    const requested = stubApi([]);
    renderObserve(<ObserveView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.forbidden.title)).toBeInTheDocument();
    expect(screen.getByText('furion-sandbox.observability.view')).toBeInTheDocument();
    expect(requested).toEqual([]);
  });
});
