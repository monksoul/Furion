import type { ReactNode } from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { RuntimeView } from '@/components/runtime/RuntimeView';
import { HostMonitorView } from '@/components/runtime/HostMonitorView';
import HostTrendChart from '@/components/runtime/monitor/HostTrendChart';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';
import { HOST_MONITOR } from '../support/host-monitor';
import { RUNTIME_MONITOR_WINDOW_ID } from '@/lib/app-window';
import { usePreferences } from '@/stores/preferences';
import { useAppWindows } from '@/stores/app-windows';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});
vi.mock('next/dynamic', () => ({ default: () => () => null }));

function renderConsole(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

function monitorRoutes() {
  return [{ path: '/host/monitor', body: HOST_MONITOR }];
}

describe('运行工作区资源视图', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('view=monitor 按顺序展示硬件资源、系统信息、应用信息与采样趋势', async () => {
    signIn();
    queryState.params = new URLSearchParams('view=monitor');
    const requested = stubApi(monitorRoutes());
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.hostMonitor.overviewTitle })).toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 2 }).map((heading) => heading.textContent)).toEqual([
      zhCN.hostMonitor.overviewTitle,
      zhCN.hostMonitor.systemTitle,
      zhCN.hostMonitor.applicationTitle,
    ]);
    expect(screen.getByRole('heading', { level: 3, name: zhCN.hostMonitor.diskTitle })).toBeInTheDocument();
    expect(screen.getByText('prod-host')).toBeInTheDocument();
    expect(screen.getByText('Ubuntu 24.04 LTS')).toBeInTheDocument();
    expect(screen.getByText('linux-x64')).toBeInTheDocument();
    expect(screen.getByText(zhCN.hostMonitor.kernelVersion)).toBeInTheDocument();
    expect(screen.getByText('6.8.0-45-generic')).toBeInTheDocument();
    expect(screen.getByText(zhCN.hostMonitor.systemUptime)).toBeInTheDocument();
    expect(screen.getByText('3天 5小时')).toBeInTheDocument();
    expect(screen.getByText('6.0.0-preview.42')).toBeInTheDocument();
    expect(screen.getByText('/srv/furion/host')).toBeInTheDocument();
    expect(screen.getByText('192.168.1.5')).toBeInTheDocument();
    expect(screen.getByText('http://0.0.0.0:5120')).toBeInTheDocument();
    expect(screen.getByText('12.5%')).toBeInTheDocument();
    expect(screen.getAllByText('50%').length).toBeGreaterThan(0);
    expect(screen.getByText('60%')).toBeInTheDocument();
    expect(screen.getByText('4321')).toBeInTheDocument();
    expect(screen.getByText('371')).toBeInTheDocument();
    expect(screen.getByText(zhCN.hostMonitor.processCount)).toBeInTheDocument();
    expect(screen.getByText(zhCN.hostMonitor.processors)).toBeInTheDocument();
    expect(screen.getByText('8 核 · 16 线程')).toBeInTheDocument();
    expect(screen.getByText(zhCN.hostMonitor.diskIo)).toBeInTheDocument();
    expect(screen.getByText('2 MB/s')).toBeInTheDocument();
    expect(screen.getByText(zhCN.hostMonitor.resourceUsage)).toBeInTheDocument();
    expect(screen.getByText('CPU 使用率 3.7%')).toBeInTheDocument();
    expect(screen.getByText('内存占用 256 MB')).toBeInTheDocument();
    expect(document.body.textContent).toContain('Asia/Shanghai');
    await waitFor(() => expect(requested.some((url) => url.endsWith('/host/monitor'))).toBe(true));
    expect(requested.every((url) => url.endsWith('/host/monitor'))).toBe(true);
  });

  it('监听地址渲染为可在新窗口打开的外链', async () => {
    signIn();
    queryState.params = new URLSearchParams('view=monitor');
    stubApi(monitorRoutes());
    renderConsole(<RuntimeView locale="zh-CN" />);

    const link = await screen.findByRole('link', { name: /http:\/\/0\.0\.0\.0:5120/ });
    expect(link).toHaveAttribute('href', 'http://0.0.0.0:5120/');
    expect(link).toHaveAttribute('target', '_blank');
    expect(link.getAttribute('rel')).toContain('noopener');
  });

  it('只有 host.view 权限时默认进入资源视图，且不请求其他宿主端点', async () => {
    signIn({
      settingsView: false,
      settingsManage: false,
      hostRestart: false,
      pluginsView: false,
      healthView: false,
      hostView: true,
    });
    const requested = stubApi(monitorRoutes());
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.hostMonitor.overviewTitle })).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.hostView)).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.runtime.monitorView).length).toBeGreaterThan(0);
    expect(screen.queryByText(zhCN.runtime.configView)).toBeNull();
    expect(screen.queryByRole('button', { name: zhCN.runtime.restart })).toBeNull();
    await waitFor(() => expect(requested.some((url) => url.includes('/host/monitor'))).toBe(true));
    expect(
      requested.some((url) => url.includes('/health') || url.includes('/frontend') || url.includes('/settings')),
    ).toBe(false);
  });

  it('缺少 host.view 时 view=monitor 回退宿主视图并提示权限', async () => {
    signIn({ hostView: false });
    queryState.params = new URLSearchParams('view=monitor');
    const requested = stubApi([
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
      {
        path: '/health',
        body: {
          instanceId: 'instance-1',
          startedAtUtc: '2026-01-01T00:00:00Z',
          status: 'healthy',
          totalDurationMs: 1,
          checks: [],
        },
      },
    ]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.runtime.monitorViewForbidden)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.monitorViewForbiddenDescription)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.runtime.hostFactsTitle)).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/host/monitor'))).toBe(false);
  });

  it('快照请求失败显示可重试错误', async () => {
    signIn();
    const requested = stubApi([
      { path: '/host/monitor', body: { code: 'test.failure', detail: 'monitor unavailable' }, status: 500 },
    ]);
    renderConsole(<HostMonitorView locale="zh-CN" />);

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    const before = requested.filter((url) => url.endsWith('/host/monitor')).length;
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    await waitFor(() =>
      expect(requested.filter((url) => url.endsWith('/host/monitor')).length).toBeGreaterThan(before),
    );
  });

  it('磁盘为空与进程数不可用时显示空态和占位', async () => {
    signIn();
    const requested = stubApi([
      {
        path: '/host/monitor',
        body: {
          ...HOST_MONITOR,
          hardware: { ...HOST_MONITOR.hardware, disks: [], processCount: null, physicalCores: null },
        },
      },
    ]);
    renderConsole(<HostMonitorView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.hostMonitor.noDisks)).toBeInTheDocument();
    expect(screen.getAllByText('—').length).toBeGreaterThan(0);
    expect(screen.getByText(zhCN.hostMonitor.processCount)).toBeInTheDocument();
    expect(screen.getByText('16 线程')).toBeInTheDocument();
    expect(requested.length).toBeGreaterThanOrEqual(1);
  });

  it('有回收权限时点击按钮发起一次强制回收', async () => {
    signIn();
    const requested = stubApi([
      {
        path: '/host/memory/collect',
        body: { beforeBytes: 2048, afterBytes: 1024, freedBytes: 1024, durationMilliseconds: 12.5 },
      },
      ...monitorRoutes(),
    ]);
    renderConsole(<HostMonitorView locale="zh-CN" />);

    const button = await screen.findByRole('button', { name: zhCN.hostMonitor.collectGarbage });
    await userEvent.click(button);

    await waitFor(() => expect(requested.some((url) => url.endsWith('/host/memory/collect'))).toBe(true));
  });

  it('回收进行中时按稳定码给出本地化提示，不展示后端英文原文', async () => {
    signIn();
    stubApi([
      {
        path: '/host/memory/collect',
        status: 409,
        body: { code: 'host.garbage_collection_in_progress', message: 'A garbage collection is already running.' },
      },
      ...monitorRoutes(),
    ]);
    renderConsole(<HostMonitorView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.hostMonitor.collectGarbage }));

    expect(await screen.findByText(zhCN.errors.gcInProgress.message)).toBeInTheDocument();
    expect(screen.getByText(zhCN.errors.gcInProgress.next)).toBeInTheDocument();
    expect(screen.queryByText('A garbage collection is already running.')).toBeNull();
  });

  it('缺少回收权限时不显示回收按钮', async () => {
    signIn({ hostCollectGarbage: false });
    const requested = stubApi(monitorRoutes());
    renderConsole(<HostMonitorView locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.hostMonitor.applicationTitle })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.hostMonitor.collectGarbage })).toBeNull();
    expect(requested.some((url) => url.includes('/host/memory/collect'))).toBe(false);
  });
});

describe('资源视图在应用中打开', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams('view=monitor');
    usePreferences.setState({ windowMode: false });
    useAppWindows.getState().closeAll();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    usePreferences.setState({ windowMode: false });
    useAppWindows.getState().closeAll();
  });

  it('多窗视图开启时显示按钮，点击后打开资源监控窗口', async () => {
    signIn();
    usePreferences.setState({ windowMode: true });
    stubApi(monitorRoutes());
    renderConsole(<RuntimeView locale="zh-CN" />);

    const button = await screen.findByRole('button', { name: zhCN.plugins.actions.openInApp });
    await userEvent.click(button);

    const state = useAppWindows.getState();
    expect(state.windows.map((item) => item.pluginId)).toEqual([RUNTIME_MONITOR_WINDOW_ID]);
    expect(state.windows[0]?.name).toBe(zhCN.runtime.monitorView);
    expect(state.activePluginId).toBe(RUNTIME_MONITOR_WINDOW_ID);
  });

  it('多窗视图关闭时不显示按钮', async () => {
    signIn();
    stubApi(monitorRoutes());
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.hostMonitor.overviewTitle })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.openInApp })).toBeNull();
  });
});

describe('宿主采样趋势图', () => {
  it('存在采样点时展示最新摘要与采样口径', async () => {
    renderConsole(<HostTrendChart trend={HOST_MONITOR.trend} locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.hostMonitor.trendTitle })).toBeInTheDocument();
    expect(document.body.textContent).toContain('最新 CPU 12.5%，内存 50%');
    expect(screen.getByText(zhCN.hostMonitor.trendHint)).toBeInTheDocument();
  });

  it('没有采样点时显示等待空态', async () => {
    renderConsole(<HostTrendChart trend={{ ...HOST_MONITOR.trend, samples: [] }} locale="zh-CN" />);

    expect(await screen.findByText(zhCN.hostMonitor.trendEmpty)).toBeInTheDocument();
    expect(screen.getByText(zhCN.hostMonitor.trendEmptyDescription)).toBeInTheDocument();
  });
});
