import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import zhCN from '../../messages/zh-CN.json';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { AttentionDrawer } from '@/components/shell/AttentionDrawer';
import { PluginsAttentionView } from '@/components/plugins/PluginsAttentionView';
import { goToQueryUrl } from '@/lib/query';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, NOW_UTC, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

// jsdom 的 window.location.assign 不可配置，无法 spy；这里只替换跳转函数，
// 保留 writeQuery 等其余实现，用调用参数断言「跳转动作」而不是伪造整页导航。
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, goToQueryUrl: vi.fn() };
});

const HEALTH_DEMO = {
  pluginId: 'health-demo',
  status: 'unhealthy',
  checkedAtUtc: NOW_UTC,
  checks: [{ name: 'probe', status: 'unhealthy', description: 'kernel probe failed', durationMs: 3, kernel: false }]
};

const ATTENTION_ROUTES = [
  { path: '/plugins/pending-restarts', body: [{ pluginId: 'pending-demo', version: '2.0.0', reason: 'upgrade' }] },
  { path: '/plugins/pending-cleanup', body: [] },
  { path: '/plugins/cleanup-dead-letters', body: [] },
  { path: '/plugins/residue', body: [{ pluginId: 'residue-demo', status: 'restart-pending', staleBackup: false }] },
  { path: '/plugins/health-demo/health', body: HEALTH_DEMO },
  { path: '/health/plugins', body: { items: [{ pluginId: 'health-demo', status: 'unhealthy', checkedAtUtc: NOW_UTC, checks: [] }] } }
];

function openDrawerAtStart(): void {
  useUi.setState({ attentionOpen: true, taskTrayOpen: false, paletteOpen: false, shortcutsOpen: false });
}

describe('待处理抽屉按条目类型给出不同动作', () => {
  // 弹层走 next/dynamic 懒加载；冷缓存下首次导入可能晚于断言窗口，提前加载只影响测试计时。
  beforeAll(async () => {
    await Promise.all([
      import('@/components/plugins/PluginHealthDialog'),
      import('@/components/plugins/ResidueDiagnosticsDialog')
    ]);
  });

  beforeEach(() => {
    applyTestTokens();
    signIn();
    useTasks.setState({ tasks: [] });
    vi.mocked(goToQueryUrl).mockClear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useUi.setState({ attentionOpen: false, taskTrayOpen: false });
  });

  it('健康类打开健康详情对话框并关闭抽屉', async () => {
    stubApi(ATTENTION_ROUTES);
    openDrawerAtStart();
    renderWithIntl(<AttentionDrawer locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: '打开健康详情' }));
    expect(await screen.findByRole('heading', { name: '健康详情' })).toBeInTheDocument();
    expect(await screen.findByText('probe')).toBeInTheDocument();
    expect(screen.getByText('kernel probe failed')).toBeInTheDocument();
    expect(useUi.getState().attentionOpen).toBe(false);
  });

  it('残留类打开残留诊断对话框，不再一律打开插件页', async () => {
    stubApi(ATTENTION_ROUTES);
    openDrawerAtStart();
    renderWithIntl(<AttentionDrawer locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: '查看残留诊断' }));
    const heading = await screen.findByRole('heading', { name: '残留诊断' });
    const dialog = heading.closest('dialog');
    expect(dialog).not.toBeNull();
    expect(within(dialog as HTMLElement).getByText('待重启收尾')).toBeInTheDocument();
    expect(within(dialog as HTMLElement).getByText('需重启宿主收尾，重启后才会真正回收。')).toBeInTheDocument();
    expect(vi.mocked(goToQueryUrl)).not.toHaveBeenCalled();
    expect(useUi.getState().attentionOpen).toBe(false);
  });

  it('待重启类跳转到插件待处理视图并关闭抽屉', async () => {
    stubApi(ATTENTION_ROUTES);
    openDrawerAtStart();
    renderWithIntl(<AttentionDrawer locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: '查看待处理' }));
    expect(vi.mocked(goToQueryUrl)).toHaveBeenCalledWith('/zh-CN/plugins/?view=attention');
    expect(useUi.getState().attentionOpen).toBe(false);
    expect(screen.queryByRole('heading', { name: '健康详情' })).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: '残留诊断' })).not.toBeInTheDocument();
  });
});

describe('插件待处理页直接重启宿主', () => {
  const RESTART_ROUTES = [
    { path: '/plugins/pending-restarts', body: [{ pluginId: 'demo', version: '1.0.0', reason: 'upgrade' }] },
    { path: '/plugins/pending-cleanup', body: [] },
    { path: '/plugins/cleanup-dead-letters', body: [] },
    { path: '/plugins/residue', body: [] },
    { path: '/host/restart', body: { restarted: true, failureReason: null } },
    { path: '/health', body: { status: 'healthy', totalDurationMs: 1, checks: [] } }
  ];

  beforeEach(() => {
    applyTestTokens();
    signIn();
    useTasks.setState({ tasks: [] });
    vi.mocked(goToQueryUrl).mockClear();
    useUi.setState({ attentionOpen: false, taskTrayOpen: false, paletteOpen: false, shortcutsOpen: false });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    useUi.setState({ attentionOpen: false, taskTrayOpen: false });
  });

  it('确认后留在当前页执行重启并打开任务托盘', async () => {
    stubApi(RESTART_ROUTES);
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.plugins.attention.restartNow }));
    // 沿用 runtime 的重启文案，而不是跳到运行时页自动弹确认框。
    expect(await screen.findByText('重启宿主？')).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.restartDescription)).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: '重启并等待恢复' }));

    await waitFor(() => expect(useUi.getState().taskTrayOpen).toBe(true));
    const task = useTasks.getState().tasks.find((entry) => entry.kind === 'restart');
    expect(task).toBeDefined();
    expect(vi.mocked(goToQueryUrl)).not.toHaveBeenCalled();

    await waitFor(
      () => expect(useTasks.getState().tasks.find((entry) => entry.kind === 'restart')?.status).toBe('accepted'),
      { timeout: 8000 }
    );
    expect(vi.mocked(goToQueryUrl)).not.toHaveBeenCalled();
  });

  it('没有 host.restart 权限时不渲染重启按钮', async () => {
    signIn({ hostRestart: false });
    stubApi(RESTART_ROUTES);
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText('demo')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.attention.restartNow })).not.toBeInTheDocument();
  });
});
