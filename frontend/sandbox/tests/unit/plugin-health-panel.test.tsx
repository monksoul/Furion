import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { PluginHealthPanel } from '@/components/plugins/PluginHealthPanel';
import zhCN from '../../messages/zh-CN.json';
import { applyTestTokens, NOW_UTC, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const PLUGIN_ID = 'health-clear-demo';

const HEALTH = {
  pluginId: PLUGIN_ID,
  status: 'healthy',
  checkedAtUtc: NOW_UTC,
  checks: [{ name: 'database', status: 'healthy', description: 'ok', durationMs: 1, kernel: false }],
};

describe('插件详情健康分区', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('运行中的插件加载检查项', async () => {
    stubApi([{ path: `/plugins/${PLUGIN_ID}/health`, body: HEALTH }]);
    renderWithIntl(<PluginHealthPanel pluginId={PLUGIN_ID} locale="zh-CN" isRunning />);

    expect(await screen.findByText('database')).toBeInTheDocument();
  });

  it('插件未运行时显示不适用说明且不请求健康接口', () => {
    const requested = stubApi([{ path: `/plugins/${PLUGIN_ID}/health`, body: HEALTH }]);
    renderWithIntl(<PluginHealthPanel pluginId={PLUGIN_ID} locale="zh-CN" isRunning={false} />);

    expect(screen.getByText(zhCN.plugins.healthNotRunning)).toBeInTheDocument();
    expect(screen.queryByText('database')).not.toBeInTheDocument();
    expect(requested).toEqual([]);
  });

  it('手动刷新会重新请求健康接口', async () => {
    const requested = stubApi([{ path: `/plugins/${PLUGIN_ID}/health`, body: HEALTH }]);
    renderWithIntl(<PluginHealthPanel pluginId={PLUGIN_ID} locale="zh-CN" isRunning />);

    expect(await screen.findByText('database')).toBeInTheDocument();
    const count = (): number => requested.filter((url) => url.includes(`/plugins/${PLUGIN_ID}/health`)).length;
    const before = count();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.refresh }));
    await waitFor(() => expect(count()).toBeGreaterThan(before));
  });

  it('运行中插件健康接口 404 时显示可重试错误', async () => {
    stubApi([
      { path: `/plugins/${PLUGIN_ID}/health`, body: { code: 'test.not_found', detail: 'target removed' }, status: 404 },
    ]);
    renderWithIntl(<PluginHealthPanel pluginId={PLUGIN_ID} locale="zh-CN" isRunning />);

    expect(await screen.findByText(zhCN.errors.notFound.message)).toBeInTheDocument();
  });
});
