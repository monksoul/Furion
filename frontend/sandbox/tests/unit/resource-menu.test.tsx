import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { CommandBar } from '@/components/shell/CommandBar';
import { LocationProvider } from '@/lib/location';
import { applyTestTokens, NOW_UTC, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { jsonResponse, stubApi } from '../support/api';

const goToQueryUrl = vi.hoisted(() => vi.fn());
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, goToQueryUrl };
});

const ATTENTION_ROUTES = [
  { path: '/plugins/pending-restarts', body: [] },
  { path: '/plugins/pending-cleanup', body: [] },
  { path: '/plugins/cleanup-dead-letters', body: [] },
  { path: '/plugins/residue', body: [] },
  { path: '/plugins', body: { items: [] } },
  { path: '/health/plugins', body: { items: [] } },
];

const MONITOR = {
  systemInfo: {
    operatingSystem: 'Linux',
    architecture: 'X64',
    hostName: 'sandbox-host',
    is64BitOperatingSystem: true,
    environment: 'Production',
    dotNetVersion: '11.0.0',
    runtime: '.NET',
    runtimeIdentifier: 'linux-x64',
    uptimeSeconds: 3600,
    kernelVersion: '6.8.0',
    timeZone: { id: 'UTC', displayName: 'UTC', utcOffset: '+00:00' },
  },
  applicationInfo: {
    version: '6.0.0',
    processPath: '/app/Furion.Samples.Host',
    baseDirectory: '/app',
    startedAtUtc: NOW_UTC,
    uptimeSeconds: 120,
    processId: 42,
    processCpuUsagePercent: 1.5,
    processWorkingSetBytes: 268435456,
    processDiskReadBytesPerSecond: 0,
    processDiskWriteBytesPerSecond: 0,
    localAddresses: [],
    listeningAddresses: [],
    timeZone: { id: 'UTC', displayName: 'UTC', utcOffset: '+00:00' },
  },
  hardware: {
    logicalProcessors: 8,
    physicalCores: 4,
    processCount: 105,
    totalMemoryBytes: 34359738368,
    usedMemoryBytes: 17179869184,
    availableMemoryBytes: 17179869184,
    memoryUsagePercent: 50,
    cpuUsagePercent: 12.5,
    diskReadBytesPerSecond: 2048,
    diskWriteBytesPerSecond: 1024,
    disks: [],
    sampledAtUtc: NOW_UTC,
  },
  trend: { intervalSeconds: 2, capacity: 60, samples: [] },
};

function renderBar(): void {
  renderWithIntl(
    <LocationProvider>
      <CommandBar locale="zh-CN" />
    </LocationProvider>,
  );
}

describe('顶栏资源概览下拉', () => {
  let requested: string[];

  beforeEach(() => {
    applyTestTokens();
    signIn();
    goToQueryUrl.mockClear();
    requested = stubApi([...ATTENTION_ROUTES, { path: '/host/monitor', body: MONITOR }]);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('打开后才读取资源快照并展示核心指标', async () => {
    renderBar();
    const trigger = await screen.findByRole('button', { name: zhCN.commandBar.resources });
    await screen.findByText(zhCN.app.name);
    expect(requested.some((url) => url.includes('/host/monitor'))).toBe(false);

    await userEvent.click(trigger);
    const dialog = await screen.findByRole('dialog', { name: zhCN.commandBar.resources });

    expect(await within(dialog).findByText('12.5%')).toBeInTheDocument();
    expect(within(dialog).getByText('50%')).toBeInTheDocument();
    expect(within(dialog).getByText('4 核 · 8 线程')).toBeInTheDocument();
    expect(within(dialog).getByText('105')).toBeInTheDocument();
    expect(within(dialog).getByText('3 KB/s')).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/host/monitor'))).toBe(true);
  });

  it('点击查看全部资源跳转到资源页', async () => {
    renderBar();
    await userEvent.click(await screen.findByRole('button', { name: zhCN.commandBar.resources }));
    const dialog = await screen.findByRole('dialog', { name: zhCN.commandBar.resources });
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.commandBar.viewAllResources }));

    expect(goToQueryUrl).toHaveBeenCalledWith('/zh-CN/runtime/?view=monitor');
  });

  it('缺少宿主资源查看权限时不显示资源入口', async () => {
    signIn({ hostView: false });
    renderBar();

    await screen.findByText(zhCN.app.name);
    expect(screen.queryByRole('button', { name: zhCN.commandBar.resources })).not.toBeInTheDocument();
  });

  it('资源接口失败时在弹出层显示错误与重试', async () => {
    stubApi([...ATTENTION_ROUTES, { path: '/host/monitor', body: { code: 'server_error' }, status: 500 }]);
    renderBar();
    await userEvent.click(await screen.findByRole('button', { name: zhCN.commandBar.resources }));
    const dialog = await screen.findByRole('dialog', { name: zhCN.commandBar.resources });

    expect(await within(dialog).findByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
  });

  it('已有快照后刷新失败仍在弹出层显示错误，同时保留上次读数', async () => {
    let monitorReads = 0;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
        if (url.includes('/host/monitor')) {
          monitorReads++;
          return monitorReads === 1
            ? jsonResponse(MONITOR)
            : jsonResponse({ code: 'server_error', detail: 'monitor failed' }, 500);
        }
        const route = ATTENTION_ROUTES.find((entry) => url.includes(entry.path));
        return route === undefined ? jsonResponse({ code: 'test.not_found' }, 404) : jsonResponse(route.body);
      }),
    );
    renderBar();
    await userEvent.click(await screen.findByRole('button', { name: zhCN.commandBar.resources }));
    const dialog = await screen.findByRole('dialog', { name: zhCN.commandBar.resources });
    expect(await within(dialog).findByText('12.5%')).toBeInTheDocument();

    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.common.refresh }));

    expect(await within(dialog).findByText(zhCN.errors.server.message)).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
    expect(within(dialog).getByText('12.5%')).toBeInTheDocument();
  });
});
