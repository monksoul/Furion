import { screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginProcessCard } from '@/components/plugins/detail/PluginProcessCard';
import { apiKeys } from '@/lib/api/keys';
import { AUTO_REFRESH_MS } from '@/lib/constants';
import { PluginProcessSchema } from '@/lib/api/schemas';
import { renderWithIntl, applyTestTokens } from '../support/render';
import { stubApi } from '../support/api';

const RUNTIME = {
  pluginId: 'demo',
  processId: 4321,
  startedAtUtc: '2026-12-21T19:44:57Z',
  uptimeSeconds: 125,
  cpuUsagePercent: 1.2,
  workingSetBytes: 268435456,
  diskReadBytesPerSecond: 1572864,
  diskWriteBytesPerSecond: 524288,
};

describe('插件进程信息契约', () => {
  it('接受完整运行信息', () => {
    expect(PluginProcessSchema.safeParse(RUNTIME).success).toBe(true);
  });

  it('接受首次读取的空 CPU 使用率', () => {
    expect(PluginProcessSchema.safeParse({ ...RUNTIME, cpuUsagePercent: null }).success).toBe(true);
  });

  it('拒绝非法字段', () => {
    expect(PluginProcessSchema.safeParse({ ...RUNTIME, processId: '4321' }).success).toBe(false);
    expect(PluginProcessSchema.safeParse({ ...RUNTIME, workingSetBytes: null }).success).toBe(false);
  });

  it('编码插件标识', () => {
    expect(apiKeys.pluginProcess('my plugin')).toBe('/plugins/my%20plugin/process');
  });

  it('自动刷新间隔为三秒', () => {
    expect(AUTO_REFRESH_MS).toBe(3000);
  });
});

describe('插件进程信息卡片', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    applyTestTokens();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('运行中显示进程信息与资源占用', async () => {
    stubApi([{ path: apiKeys.pluginProcess('demo'), body: RUNTIME }]);
    renderWithIntl(<PluginProcessCard pluginId="demo" isRunning locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.processInfo)).toBeInTheDocument();
    expect(screen.getByText('4321')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.processCpuUsage + ' 1.2%')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.processMemoryUsage + ' 256 MB')).toBeInTheDocument();
  });

  it('未运行时显示空态', async () => {
    renderWithIntl(<PluginProcessCard pluginId="demo" isRunning={false} locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.processNotRunning)).toBeInTheDocument();
  });

  it('进程消失时显示空态', async () => {
    stubApi([{ path: apiKeys.pluginProcess('demo'), body: null, status: 404 }]);
    renderWithIntl(<PluginProcessCard pluginId="demo" isRunning locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.processNotRunning)).toBeInTheDocument();
  });
});
