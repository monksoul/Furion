import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { PluginHealthDialog } from '@/components/plugins/PluginHealthDialog';
import { applyTestTokens, NOW_UTC, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const HEALTH = {
  pluginId: 'demo',
  status: 'unhealthy',
  checkedAtUtc: NOW_UTC,
  checks: [
    { name: 'database', status: 'unhealthy', description: 'connection refused', durationMs: 12.5, kernel: false },
    { name: 'self', status: 'healthy', description: null, durationMs: 0.4, kernel: true },
  ],
};

function renderDialog(pluginId: string | null = 'demo') {
  const onOpenChange = vi.fn();
  renderWithIntl(<PluginHealthDialog pluginId={pluginId} locale="zh-CN" onOpenChange={onOpenChange} />);
  return { onOpenChange };
}

describe('插件健康详情对话框', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('展示整体状态与检查项表格（名称/状态/说明/耗时）', async () => {
    stubApi([{ path: '/plugins/demo/health', body: HEALTH }]);
    renderDialog();

    expect(await screen.findByRole('heading', { name: '健康详情' })).toBeInTheDocument();
    expect((await screen.findAllByText('异常')).length).toBe(2);

    expect(screen.getByRole('columnheader', { name: '检查项' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: '状态' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: '说明' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: '耗时' })).toBeInTheDocument();

    const databaseRow = screen.getByRole('row', { name: /database/ });
    expect(within(databaseRow).getByText('异常')).toBeInTheDocument();
    expect(within(databaseRow).getByText('connection refused')).toBeInTheDocument();
    expect(within(databaseRow).getByText('12.5 ms')).toBeInTheDocument();

    const selfRow = screen.getByRole('row', { name: /self/ });
    expect(within(selfRow).getByText('健康')).toBeInTheDocument();
    expect(within(selfRow).getByText('无')).toBeInTheDocument();
    expect(within(selfRow).getByText('0.4 ms')).toBeInTheDocument();
    expect(screen.queryByText('null')).not.toBeInTheDocument();
  });

  it('健康状态使用健康标签而不是原始英文枚举', async () => {
    stubApi([{ path: '/plugins/demo/health', body: { ...HEALTH, status: 'healthy', checks: [] } }]);
    renderDialog();

    expect(await screen.findByText('健康')).toBeInTheDocument();
    expect(screen.queryByText('healthy')).not.toBeInTheDocument();
  });

  it('没有检查项时给出空态', async () => {
    stubApi([{ path: '/plugins/demo/health', body: { ...HEALTH, checks: [] } }]);
    renderDialog();

    expect(await screen.findByText('插件未注册健康检查。')).toBeInTheDocument();
  });

  it('手动刷新会重新请求健康接口', async () => {
    const requested = stubApi([{ path: '/plugins/demo/health', body: HEALTH }]);
    renderDialog();

    expect(await screen.findAllByText('database')).not.toHaveLength(0);
    const count = (): number => requested.filter((url) => url.includes('/plugins/demo/health')).length;
    const before = count();
    await userEvent.click(screen.getByRole('button', { name: '刷新' }));
    await waitFor(() => expect(count()).toBeGreaterThan(before));
  });

  it('请求失败时展示可重试错误态', async () => {
    stubApi([{ path: '/plugins/demo/health', body: { code: 'server_error' }, status: 500 }]);
    renderDialog();

    expect(await screen.findByText('宿主处理请求时出错。')).toBeInTheDocument();
    const retry = screen.getByRole('button', { name: '重试' });
    await userEvent.click(retry);
  });

  it('关闭状态不请求健康接口也不渲染标题', async () => {
    const requested = stubApi([{ path: '/plugins/demo/health', body: HEALTH }]);
    renderDialog(null);

    expect(screen.queryByRole('heading', { name: '健康详情' })).not.toBeInTheDocument();
    await waitFor(() => expect(requested).toHaveLength(0));
  });
});
