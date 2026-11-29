import type { ReactNode } from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { MetricsView } from '@/components/observe/MetricsView';
import MetricsCharts from '@/components/observe/MetricsCharts';
import { applyTestTokens, resetConsoleSession } from '../support/render';
import { stubApi } from '../support/api';

/** 地址查询串由用例控制，组件其余 query 能力保持真实实现。 */
const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

/** 指标图表按需加载：视图用例不渲染 Recharts，空态用例单独直连组件。 */
vi.mock('next/dynamic', () => ({ default: () => () => null }));

/** 用中英文案、独立 SWR 缓存与 Astryx 层级容器渲染观测视图。 */
function renderObserve(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>
  );
}

const METRICS = {
  eventDelivery: { published: 3, delivered: 3, failed: 0, canceled: 0, handlers: 1, partitions: 1 },
  buffers: { events: 2, logs: 4 },
  watchdog: { timeouts: 5, activeGuards: 1 }
};

const ZERO_METRICS = {
  eventDelivery: { published: 0, delivered: 0, failed: 0, canceled: 0, handlers: 0, partitions: 0 },
  buffers: { events: 0, logs: 0 },
  watchdog: { timeouts: 0, activeGuards: 0 }
};

describe('指标视图', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams();
    window.history.replaceState({}, '', '/zh-CN/observe/?view=metrics');
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('三组指标各占一张卡片，并说明快照与采样口径', async () => {
    stubApi([{ path: '/observability/metrics', body: METRICS }]);
    renderObserve(<MetricsView locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.observe.metricsEventDelivery })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.observe.buffers })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.observe.watchdog })).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.metricsSnapshotHint)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.metricsEventDeliveryDescription)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.buffersDescription)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.watchdogDescription)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.watchdogSamplingHint)).toBeInTheDocument();
  });

  it('首屏加载显示骨架', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    renderObserve(<MetricsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.common.loading)).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: zhCN.observe.metricsEventDelivery })).toBeNull();
  });

  it('请求失败显示可重试错误并在重试时重发请求', async () => {
    const requested = stubApi([{ path: '/observability/metrics', body: { code: 'test.failure', detail: 'metrics unavailable' }, status: 500 }]);
    renderObserve(<MetricsView locale="zh-CN" />);

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    const before = requested.filter((url) => url.includes('/observability/metrics')).length;
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    await waitFor(() => expect(requested.filter((url) => url.includes('/observability/metrics')).length).toBeGreaterThan(before));
  });

  it('没有投递与缓冲记录时图表显示空态', async () => {
    renderObserve(<MetricsCharts metrics={ZERO_METRICS} locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.noDelivery)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.noBuffers)).toBeInTheDocument();
  });

  it('有投递记录时图表给出数值摘要', async () => {
    renderObserve(<MetricsCharts metrics={METRICS} locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.chartDelivery)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.chartBuffers)).toBeInTheDocument();
    expect(document.body.textContent).toContain('已发布 3');
    expect(document.body.textContent).toContain('事件缓冲 2');
  });
});
