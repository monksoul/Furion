import type { ReactNode } from 'react';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { RuntimeView } from '@/components/runtime/RuntimeView';
import { HostView } from '@/components/runtime/HostView';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { SANDBOX_PERMISSIONS } from '@/lib/authz';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { stubApi } from '../support/api';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

function renderConsole(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

const BOOTSTRAP = { apiPrefix: '/furion', brainVersion: '6.0.0+build.1', plugins: [] };
const HEALTH = {
  instanceId: 'instance-host-1',
  startedAtUtc: '2026-01-01T00:00:00Z',
  status: 'healthy',
  totalDurationMs: 2.3,
  checks: [{ name: 'self', status: 'healthy', durationMs: 1.1, description: null }],
};

describe('运行时页门控', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('只有 host.restart 时进入宿主视图，不显示配置页签', async () => {
    signIn({ settingsView: false, settingsManage: false, hostRestart: true });
    const requested = stubApi([
      { path: '/frontend', body: BOOTSTRAP },
      { path: '/health', body: HEALTH },
    ]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByRole('button', { name: zhCN.runtime.restart })).toBeInTheDocument();
    expect(screen.getByText('instance-host-1')).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.hostStartedAt)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.runtime.configView)).not.toBeInTheDocument();
    await waitFor(() => expect(requested.some((url) => url.includes('/frontend'))).toBe(true));
  });

  it('只有 settings.view 时默认进入配置视图并显示配置页签，没有宿主页签与重启入口', async () => {
    signIn({
      settingsView: true,
      settingsManage: false,
      hostRestart: false,
      hostView: false,
      pluginsView: false,
      healthView: false,
    });
    const requested = stubApi([{ path: '/settings', body: { entries: [], storage: 'file' } }]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByRole('radio', { name: zhCN.runtime.configView })).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.scriptsView)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.runtime.hostView)).toBeNull();
    expect(screen.queryByRole('button', { name: zhCN.runtime.restart })).toBeNull();
    expect(screen.queryByText(zhCN.runtime.restartCardTitle)).toBeNull();
    await waitFor(() => expect(requested.some((url) => url.includes('/settings'))).toBe(true));
    expect(requested.some((url) => url.includes('/frontend') || url.includes('/health'))).toBe(false);
  });

  it('settings.view 账号深链宿主视图时回退配置视图并提示', async () => {
    signIn({
      settingsView: true,
      settingsManage: false,
      hostRestart: false,
      hostView: false,
      pluginsView: false,
      healthView: false,
    });
    queryState.params = new URLSearchParams('view=host');
    const requested = stubApi([{ path: '/settings', body: { entries: [], storage: 'file' } }]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByRole('radio', { name: zhCN.runtime.configView })).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.hostViewForbidden)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.hostViewForbiddenDescription)).toBeInTheDocument();
    await waitFor(() => expect(requested.some((url) => url.includes('/settings'))).toBe(true));
    expect(requested.some((url) => url.includes('/frontend') || url.includes('/health'))).toBe(false);
  });

  it('运行相关能力都没有时只显示无权限说明，且不发起任何请求', async () => {
    signIn({ settingsView: false, hostRestart: false, hostView: false });
    const requested = stubApi([]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.forbidden.title)).toBeInTheDocument();
    expect(screen.getByText(zhCN.forbidden.description)).toBeInTheDocument();
    expect(screen.getByText(SANDBOX_PERMISSIONS.settingsView)).toBeInTheDocument();
    expect(screen.getByText(SANDBOX_PERMISSIONS.hostRestart)).toBeInTheDocument();
    expect(screen.getByText(SANDBOX_PERMISSIONS.hostView)).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.runtime.gateOr)).toHaveLength(2);
    expect(requested).toEqual([]);
  });

  it('只有 host.restart 时 view=config 落回宿主视图并提示缺少配置权限', async () => {
    signIn({ settingsView: false, hostRestart: true });
    queryState.params = new URLSearchParams('view=config');
    const requested = stubApi([
      { path: '/frontend', body: BOOTSTRAP },
      { path: '/health', body: HEALTH },
    ]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByRole('button', { name: zhCN.runtime.restart })).toBeInTheDocument();
    expect(screen.queryByText(zhCN.runtime.configView)).not.toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.configViewForbidden)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.configViewForbiddenDescription)).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/settings'))).toBe(false);
  });

  it('只有 host.restart 时 view=scripts 落回宿主视图并提示缺少脚本注入权限', async () => {
    signIn({ settingsView: false, hostRestart: true });
    queryState.params = new URLSearchParams('view=scripts');
    const requested = stubApi([
      { path: '/frontend', body: BOOTSTRAP },
      { path: '/health', body: HEALTH },
    ]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByRole('button', { name: zhCN.runtime.restart })).toBeInTheDocument();
    expect(screen.queryByText(zhCN.runtime.scriptsView)).not.toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.scriptsViewForbidden)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.scriptsViewForbiddenDescription)).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/frontend/scripts'))).toBe(false);
  });

  it('脚本注入视图在页头提供添加脚本按钮并打开对话框', async () => {
    signIn({ settingsView: true });
    queryState.params = new URLSearchParams('view=scripts');
    stubApi([
      { path: '/frontend/scripts', body: { items: [], storage: 'file' } },
      { path: '/frontend', body: BOOTSTRAP },
      { path: '/health', body: HEALTH },
      { path: '/plugins', body: { items: [] } },
    ]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    const add = await screen.findByRole('button', { name: zhCN.runtime.scripts.add });
    expect(screen.getByText(zhCN.runtime.scripts.subtitle)).toBeInTheDocument();
    await userEvent.click(add);
    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    expect(await screen.findByLabelText(zhCN.runtime.scripts.contentLabel)).toBeInTheDocument();
  });
});

describe('宿主视图', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    queryState.params = new URLSearchParams();
    useTasks.setState({ tasks: [] });
    useUi.setState({ taskTrayOpen: false });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('只展示宿主版本、只读管理前缀与实时健康检查结果', async () => {
    const requested = stubApi([
      { path: '/frontend', body: BOOTSTRAP },
      { path: '/health', body: HEALTH },
    ]);
    renderConsole(<HostView locale="zh-CN" />);

    expect(await screen.findByText('6.0.0')).toBeInTheDocument();
    await waitFor(() => expect(document.body.textContent).toContain('/furion'));
    expect(screen.getByText(zhCN.runtime.hostFactsDescription)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.healthRealtimeHint)).toBeInTheDocument();
    expect(await screen.findByText('self')).toBeInTheDocument();
    await waitFor(() => expect(requested.some((url) => url.includes('/health'))).toBe(true));
  });

  it('健康检查失败时显示可重试错误', async () => {
    const requested = stubApi([
      { path: '/frontend', body: BOOTSTRAP },
      { path: '/health', body: { code: 'test.failure', detail: 'health unavailable' }, status: 500 },
    ]);
    renderConsole(<HostView locale="zh-CN" />);

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    const before = requested.filter((url) => url.includes('/health')).length;
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    await waitFor(() => expect(requested.filter((url) => url.includes('/health')).length).toBeGreaterThan(before));
  });

  it('重启确认框写明 202、503、连接中断与实例身份边界', async () => {
    stubApi([
      { path: '/host/restart', body: { restarted: false, failureReason: 'process path unavailable' }, status: 503 },
      { path: '/frontend', body: BOOTSTRAP },
      { path: '/health', body: HEALTH },
    ]);
    renderConsole(<HostView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.runtime.restart }));
    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByText(zhCN.runtime.restartDescription)).toBeInTheDocument();

    expect(screen.getByText(zhCN.runtime.restartWarningTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.restartWarningDescription)).toBeInTheDocument();
    const details = screen.getByRole('button', { name: zhCN.runtime.restartDetailsTitle });
    expect(details).toHaveAttribute('aria-expanded', 'false');
    await userEvent.click(details);
    expect(details).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByText(zhCN.runtime.restartAcceptedNote)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.restartFailedNote)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.restartConnectionNote)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.restartIdentityNote)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.restartTrayNote)).toBeInTheDocument();
  });

  it('确认重启后提交请求并打开任务托盘承接过程', async () => {
    const requested = stubApi([
      { path: '/host/restart', body: { restarted: false, failureReason: 'process path unavailable' }, status: 503 },
      { path: '/frontend', body: BOOTSTRAP },
      { path: '/health', body: HEALTH },
    ]);
    renderConsole(<HostView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.runtime.restart }));
    const dialog = await screen.findByRole('alertdialog');
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.runtime.restartConfirm }));

    await waitFor(() => expect(requested.some((url) => url.includes('/host/restart'))).toBe(true));
    expect(useUi.getState().taskTrayOpen).toBe(true);
    expect(useTasks.getState().tasks.length).toBeGreaterThan(0);
  });
});
