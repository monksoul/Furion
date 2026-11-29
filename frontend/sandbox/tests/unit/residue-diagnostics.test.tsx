import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ResidueDiagnosticsDialog } from '@/components/plugins/ResidueDiagnosticsDialog';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

interface RenderOptions {
  pluginId?: string | null;
  canRestart?: boolean;
  onRequestRestart?: () => void;
}

function renderDialog(options: RenderOptions = {}) {
  const onOpenChange = vi.fn();
  const onRequestRestart = options.onRequestRestart ?? vi.fn();
  renderWithIntl(
    <ResidueDiagnosticsDialog
      pluginId={options.pluginId === undefined ? 'demo' : options.pluginId}
      canRestart={options.canRestart ?? true}
      onOpenChange={onOpenChange}
      onRequestRestart={onRequestRestart}
    />
  );
  return { onOpenChange, onRequestRestart };
}

const RESTART_PENDING = { pluginId: 'demo', status: 'restart-pending', staleBackup: false };
const CLEAN = { pluginId: 'demo', status: 'clean', staleBackup: false };
const CLEAN_WITH_BACKUP = { pluginId: 'demo', status: 'clean', staleBackup: true };
const LEAK_SUSPECTED = { pluginId: 'demo', status: 'leak-suspected', staleBackup: false };

describe('残留诊断对话框', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('待重启收尾：展示状态、无旧版本副本与重启下一步', async () => {
    stubApi([{ path: '/plugins/residue', body: [RESTART_PENDING] }]);
    const { onRequestRestart } = renderDialog();

    expect(await screen.findByRole('heading', { name: '残留诊断' })).toBeInTheDocument();
    expect(await screen.findByText('待重启收尾')).toBeInTheDocument();
    expect(screen.getByText('需重启宿主收尾，重启后才会真正回收。')).toBeInTheDocument();
    expect(screen.getByText('无')).toBeInTheDocument();

    const restart = screen.getByRole('button', { name: '重启宿主' });
    await userEvent.click(restart);
    expect(onRequestRestart).toHaveBeenCalledTimes(1);
  });

  it('疑似泄漏同样需要重启收尾', async () => {
    stubApi([{ path: '/plugins/residue', body: [LEAK_SUSPECTED] }]);
    renderDialog();

    expect(await screen.findByText('疑似泄漏')).toBeInTheDocument();
    expect(screen.getByText('需重启宿主收尾，重启后才会真正回收。')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: '重启宿主' })).toBeInTheDocument();
  });

  it('已回收且带旧版本副本：提示下次启动自动删除且不提供重启', async () => {
    stubApi([{ path: '/plugins/residue', body: [CLEAN_WITH_BACKUP] }]);
    renderDialog();

    expect(await screen.findByText('已回收')).toBeInTheDocument();
    expect(screen.getByText('旧版本副本待清理')).toBeInTheDocument();
    expect(screen.getByText('下次启动时自动删除旧版本副本，不需要重启。')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '重启宿主' })).not.toBeInTheDocument();
  });

  it('已回收且无副本：下一步为无动作', async () => {
    stubApi([{ path: '/plugins/residue', body: [CLEAN] }]);
    renderDialog();

    expect(await screen.findByText('已回收')).toBeInTheDocument();
    expect(screen.getByText('已回收，无动作。')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '重启宿主' })).not.toBeInTheDocument();
  });

  it('报告里没有该插件时给出“没有该插件的残留报告”', async () => {
    stubApi([{ path: '/plugins/residue', body: [CLEAN] }]);
    renderDialog({ pluginId: 'missing-plugin' });

    expect(await screen.findByText('没有该插件的残留报告')).toBeInTheDocument();
  });

  it('残留接口失败时显示可重试的错误态，不显示“没有该插件的残留报告”', async () => {
    stubApi([{ path: '/plugins/residue', body: { code: 'server_error' }, status: 500 }]);
    renderDialog();

    expect(await screen.findByText('宿主处理请求时出错。')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: '重试' })).toBeInTheDocument();
    expect(screen.queryByText('没有该插件的残留报告')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '重启宿主' })).not.toBeInTheDocument();
  });

  it('没有 plugins.view 时不请求残留接口，并说明没有报告', async () => {
    signIn({ pluginsView: false });
    const requested = stubApi([{ path: '/plugins/residue', body: [RESTART_PENDING] }]);
    renderDialog();

    expect(await screen.findByText('没有该插件的残留报告')).toBeInTheDocument();
    await waitFor(() => expect(requested).toHaveLength(0));
  });

  it('展示检查范围、残留引用来源与深度诊断提示', async () => {
    const withDiagnostics = {
      pluginId: 'demo',
      status: 'leak-suspected',
      staleBackup: false,
      probes: [
        { source: 'event-subscriptions', status: 'clean' },
        { source: 'static-caches', status: 'leak' }
      ],
      leaks: [
        {
          source: 'static-caches',
          retainedCount: 3,
          recommendation: 'Clear the static cache before unloading.',
          detail: 'Demo.Cache.s_entries (3)'
        }
      ],
      suspectedCauses: ['The load context stayed alive past the reclamation window.'],
      deepDiagnosisHint: 'Run dotnet-dump against the running host.'
    };
    stubApi([{ path: '/plugins/residue', body: [withDiagnostics] }]);
    renderDialog();

    expect(await screen.findByText('检查范围')).toBeInTheDocument();
    expect(screen.getByText('事件订阅')).toBeInTheDocument();
    expect(screen.getAllByText('静态缓存').length).toBeGreaterThanOrEqual(2);
    expect(screen.getByText('发现残留')).toBeInTheDocument();
    expect(screen.getByText('3 条引用')).toBeInTheDocument();
    expect(screen.getByText('Clear the static cache before unloading.')).toBeInTheDocument();
    expect(screen.getByText('Demo.Cache.s_entries (3)')).toBeInTheDocument();
    expect(screen.getByText('可能原因')).toBeInTheDocument();
    expect(screen.getByText('深度诊断')).toBeInTheDocument();
    expect(screen.getByText('Run dotnet-dump against the running host.')).toBeInTheDocument();
  });
  it('没有 host.restart 权限时说明需要管理员重启', async () => {
    stubApi([{ path: '/plugins/residue', body: [RESTART_PENDING] }]);
    renderDialog({ canRestart: false });

    expect(await screen.findByText('需重启宿主收尾，重启后才会真正回收。')).toBeInTheDocument();
    expect(screen.getByText('当前账号缺少 host.restart 权限；请联系管理员重启宿主。')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '重启宿主' })).not.toBeInTheDocument();
  });
});
