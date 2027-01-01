import { fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PackageUploadView } from '@/components/plugins/PackageUploadView';
import { buildTaskRecord } from '@/features/tasks/task-updates';
import { SESSION_KEYS } from '@/lib/constants';
import { setQueryNavigator } from '@/lib/query';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { jsonResponse, stubApi } from '../support/api';
import { ENABLED_DETAIL, ENABLED_ROW, EMPTY_LEDGERS, stubFetchRoutes } from './task-actions-harness';

const PLUGIN_ROWS = [
  {
    pluginId: 'demo',
    name: 'Demo',
    version: '1.2.3',
    state: 'enabled',
    source: 'installed',
    slot: 'plugin',
    shape: 'inProcess',
    system: false,
    iconUrl: null,
    publicPath: null,
  },
];

function pluginRoutes() {
  return [{ path: '/plugins', body: { items: PLUGIN_ROWS } }];
}

describe('插件包上传视图', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    useTasks.setState({ tasks: [] });
    useUi.setState({ taskTrayOpen: false });
    setQueryNavigator(null);
    window.sessionStorage.removeItem(SESSION_KEYS.upgradeTask);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    useUi.setState({ taskTrayOpen: false });
    setQueryNavigator(null);
    window.sessionStorage.removeItem(SESSION_KEYS.upgradeTask);
  });

  it('无受信权限时隐藏未签名与系统插件特权选项', async () => {
    signIn({ pluginsTrust: false, pluginsManage: false });
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} />);

    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.installForm.allowUnsigned)).not.toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.installForm.confirmSystem)).not.toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.installForm.privilegedHint)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.upgradeForm.allowDowngrade)).not.toBeInTheDocument();
  });

  it('受信权限显示特权选项，安装形态不显示降级选项', async () => {
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} />);

    expect(await screen.findByText(zhCN.plugins.installForm.allowUnsigned)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.installForm.confirmSystem)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.upgradeForm.allowDowngrade)).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.installForm.submit })).toBeInTheDocument();
  });

  it('拖拽 .fpkg 到上传区域后选中文件并显示包大小', async () => {
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} />);

    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    const input = document.querySelector('input[type="file"]') as HTMLInputElement;
    const file = new File([new Uint8Array(1536)], 'demo.fpkg', { type: 'application/octet-stream' });
    fireEvent.drop(input.parentElement as HTMLElement, { dataTransfer: { files: [file] } });
    expect(await screen.findByText('demo.fpkg')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.installForm.fileSize.replace('{size}', '1.5 KB'))).toBeInTheDocument();
  });

  it('升级形态选择文件后同样显示包大小', async () => {
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="upgrade" targetId="demo" />);

    expect(await screen.findByText(/Demo · 当前版本: 1\.2\.3/)).toBeInTheDocument();
    const input = document.querySelector('input[type="file"]') as HTMLInputElement;
    await userEvent.upload(input, new File([new Uint8Array(2048)], 'demo.fpkg', { type: 'application/octet-stream' }));
    expect(await screen.findByText('demo.fpkg')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.installForm.fileSize.replace('{size}', '2 KB'))).toBeInTheDocument();
  });

  it('窗口内安装成功后调用 onClose 而非跳转', async () => {
    stubFetchRoutes([
      { method: 'POST', path: 'plugins', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: 'plugins', body: { items: [ENABLED_ROW] } },
    ]);
    const onClose = vi.fn();
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} onClose={onClose} />);
    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    const input = document.querySelector('input[type="file"]') as HTMLInputElement;
    await userEvent.upload(input, new File(['package-bytes'], 'demo.fpkg', { type: 'application/octet-stream' }));
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.installForm.submit }));

    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
  });

  it('窗口内点击取消调用 onClose', async () => {
    stubApi(pluginRoutes());
    const onClose = vi.fn();
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} onClose={onClose} />);
    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.cancel }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('升级形态显示目标当前版本与降级选项', async () => {
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="upgrade" targetId="demo" />);

    expect(await screen.findByText(/Demo · 当前版本: 1\.2\.3/)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.upgradeForm.targetHint)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.upgradeForm.allowDowngrade)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.upgradeForm.submit })).toBeInTheDocument();
  });

  it('升级系统插件且缺少信任权限时给出说明并禁用提交', async () => {
    signIn({ pluginsTrust: false, pluginsManage: false });
    stubApi([{ path: '/plugins', body: { items: [{ ...PLUGIN_ROWS[0], system: true }] } }]);
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="upgrade" targetId="demo" />);

    expect(await screen.findByText(/Demo · 当前版本: 1\.2\.3/)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.systemTrustRequiredTitle)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.upgradeForm.submit })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
  });

  it('升级目标不在列表时显示选择插件空态', async () => {
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="upgrade" targetId="ghost" />);

    expect(await screen.findByText(zhCN.plugins.selectPlugin)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.backToList })).toBeInTheDocument();
  });

  it('无安装权限时提交按钮不可用', async () => {
    signIn({ pluginsInstall: false });
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} />);

    expect(await screen.findByRole('button', { name: zhCN.plugins.installForm.submit })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
  });

  it('未选择文件时提交给出前端校验提示', async () => {
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.plugins.installForm.submit }));
    expect(await screen.findByText(zhCN.validation.packageRequired)).toBeInTheDocument();
  });

  it('上传超限时展示宿主纯文本原文，失败后保留文件可再次提交', async () => {
    const hostText = 'The plugin package is too large (2048 bytes). The limit is 1024 bytes.';
    const requests: string[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
        const method = init?.method ?? 'GET';
        requests.push(method + ' ' + url);
        if (method === 'POST') {
          return new Response(hostText, { status: 413, headers: { 'content-type': 'text/plain' } });
        }
        return jsonResponse({ items: PLUGIN_ROWS });
      }),
    );

    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} />);
    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    const input = document.querySelector('input[type="file"]') as HTMLInputElement;
    await userEvent.upload(input, new File(['package-bytes'], 'demo.fpkg', { type: 'application/octet-stream' }));
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.installForm.submit }));

    expect(await screen.findByText(hostText)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.upload.tooLargeTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.upload.tooLargeHint)).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.installForm.submit }));
    await waitFor(() => expect(requests.filter((entry) => entry.startsWith('POST '))).toHaveLength(2));
  });

  it('上传中在页内任务卡提供取消入口', async () => {
    let aborted = false;
    vi.stubGlobal(
      'fetch',
      vi.fn((_input: RequestInfo | URL, init?: RequestInit) => {
        if ((init?.method ?? 'GET') !== 'POST') {
          return Promise.resolve(jsonResponse({ items: PLUGIN_ROWS }));
        }
        return new Promise<Response>((_resolve, reject) => {
          const stop = (): void => {
            aborted = true;
            reject(new DOMException('Aborted', 'AbortError'));
          };
          if (init?.signal?.aborted === true) {
            stop();
            return;
          }
          init?.signal?.addEventListener('abort', stop, { once: true });
        });
      }),
    );

    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} />);
    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    const input = document.querySelector('input[type="file"]') as HTMLInputElement;
    await userEvent.upload(input, new File(['package-bytes'], 'demo.fpkg', { type: 'application/octet-stream' }));
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.installForm.submit }));
    await userEvent.click(await screen.findByRole('button', { name: zhCN.task.cancel }));

    await waitFor(() => expect(useTasks.getState().tasks.some((task) => task.status === 'canceled')).toBe(true));
    expect(aborted).toBe(true);
  });

  it('升级暂存待重启时跳转回插件详情', async () => {
    const navigator = vi.fn();
    setQueryNavigator(navigator);
    stubFetchRoutes([
      { method: 'POST', path: 'plugins', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      {
        path: 'plugins/pending-restarts',
        body: [{ pluginId: 'demo', version: '1.1.0', reason: 'upgrade' }],
        once: true,
      },
      ...EMPTY_LEDGERS,
      { path: 'plugins', body: { items: [ENABLED_ROW] } },
    ]);
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="upgrade" targetId="demo" />);
    expect(await screen.findByText(/Demo · 当前版本: 1\.0\.0/)).toBeInTheDocument();

    const input = document.querySelector('input[type="file"]') as HTMLInputElement;
    await userEvent.upload(input, new File(['package-bytes'], 'demo.fpkg', { type: 'application/octet-stream' }));
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.upgradeForm.submit }));

    await waitFor(() => expect(navigator).toHaveBeenCalledWith('/zh-CN/plugins/?view=detail&id=demo'));
    expect(window.sessionStorage.getItem(SESSION_KEYS.upgradeTask)).toBeNull();
  });

  it('清理受阻的升级结论同样跳转回插件详情', async () => {
    const navigator = vi.fn();
    setQueryNavigator(navigator);
    const blocked = buildTaskRecord({
      kind: 'upgrade',
      targetId: 'demo',
      targetLabel: 'Demo',
      status: 'blocked',
      stage: 'stage.cleanupBlocked',
    });
    useTasks.setState({ tasks: [blocked] });
    window.sessionStorage.setItem(
      SESSION_KEYS.upgradeTask,
      JSON.stringify({ targetId: 'demo', taskId: blocked.id, createdAt: Date.now() }),
    );
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="upgrade" targetId="demo" />);

    await waitFor(() => expect(navigator).toHaveBeenCalledWith('/zh-CN/plugins/?view=detail&id=demo'));
    expect(window.sessionStorage.getItem(SESSION_KEYS.upgradeTask)).toBeNull();
  });

  it('页面重载后按恢复指针跳转回插件详情', async () => {
    const navigator = vi.fn();
    setQueryNavigator(navigator);
    const restored = buildTaskRecord({
      kind: 'upgrade',
      targetId: 'demo',
      targetLabel: 'Demo',
      status: 'pending',
      stage: 'stage.pendingRestart',
    });
    useTasks.setState({ tasks: [restored] });
    window.sessionStorage.setItem(
      SESSION_KEYS.upgradeTask,
      JSON.stringify({ targetId: 'demo', taskId: restored.id, createdAt: Date.now() }),
    );
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="upgrade" targetId="demo" />);

    await waitFor(() => expect(navigator).toHaveBeenCalledWith('/zh-CN/plugins/?view=detail&id=demo'));
    expect(window.sessionStorage.getItem(SESSION_KEYS.upgradeTask)).toBeNull();
  });

  it('仅有 plugins.upgrade 权限时升级视图降级显示目标标识且不请求插件列表', async () => {
    signIn({ pluginsView: false, pluginsUpgrade: true });
    const navigator = vi.fn();
    setQueryNavigator(navigator);
    const requested = stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="upgrade" targetId="demo" />);

    expect(await screen.findByText(zhCN.plugins.upgradeForm.targetId.replace('{id}', 'demo'))).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.upgradeForm.targetUnavailable)).toBeInTheDocument();
    await waitFor(() => expect(requested.some((url) => url.includes('/plugins'))).toBe(false));
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.cancel }));
    expect(navigator).toHaveBeenCalledWith('/zh-CN/overview/');
  });

  it('仅有 plugins.install 权限时安装视图不请求插件列表，取消回到总览', async () => {
    signIn({ pluginsView: false, pluginsInstall: true });
    const navigator = vi.fn();
    setQueryNavigator(navigator);
    const requested = stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} />);

    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    await waitFor(() => expect(requested.some((url) => url.includes('/plugins'))).toBe(false));
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.cancel }));
    expect(navigator).toHaveBeenCalledWith('/zh-CN/overview/');
  });

  it('仅有 plugins.install 权限时安装成功回到总览', async () => {
    signIn({ pluginsView: false, pluginsInstall: true });
    const navigator = vi.fn();
    setQueryNavigator(navigator);
    stubFetchRoutes([
      { method: 'POST', path: 'plugins', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: 'plugins', body: { items: [ENABLED_ROW] } },
    ]);
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="install" targetId={null} />);
    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    const input = document.querySelector('input[type="file"]') as HTMLInputElement;
    await userEvent.upload(input, new File(['package-bytes'], 'demo.fpkg', { type: 'application/octet-stream' }));
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.installForm.submit }));

    await waitFor(() => expect(navigator).toHaveBeenCalledWith('/zh-CN/overview/'));
  });

  it('过期恢复指针不会触发跳转', async () => {
    const navigator = vi.fn();
    setQueryNavigator(navigator);
    const stale = buildTaskRecord({
      kind: 'upgrade',
      targetId: 'demo',
      targetLabel: 'Demo',
      status: 'success',
      stage: 'stage.completed',
    });
    useTasks.setState({ tasks: [stale] });
    window.sessionStorage.setItem(
      SESSION_KEYS.upgradeTask,
      JSON.stringify({ targetId: 'demo', taskId: stale.id, createdAt: Date.now() - 10 * 60_000 }),
    );
    stubApi(pluginRoutes());
    renderWithIntl(<PackageUploadView locale="zh-CN" kind="upgrade" targetId="demo" />);

    expect(await screen.findByText(/Demo · 当前版本: 1\.2\.3/)).toBeInTheDocument();
    expect(navigator).not.toHaveBeenCalled();
  });
});
