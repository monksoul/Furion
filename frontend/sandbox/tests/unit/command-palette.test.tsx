import type { ReactNode } from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { PluginRow } from '@/lib/api/schemas';
import zhCN from '../../messages/zh-CN.json';
import { CommandPaletteHost } from '@/components/shell/CommandPaletteHost';
import { useUi } from '@/stores/ui';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const routerPush = vi.hoisted(() => vi.fn());
vi.mock('next/navigation', () => ({ useRouter: () => ({ push: routerPush }) }));

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

const PLUGIN_ROWS: PluginRow[] = [
  {
    pluginId: 'demo',
    name: 'Demo',
    version: '1.0.0',
    state: 'enabled',
    source: 'installed',
    slot: 'plugin',
    shape: 'inProcess',
    system: false,
    iconUrl: null,
    publicPath: null,
  },
];
const PLUGIN_LIST = { items: PLUGIN_ROWS };

function renderPalette(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

describe('命令面板宿主', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    routerPush.mockClear();
    queryState.params = new URLSearchParams();
    useUi.setState({ paletteOpen: true, shortcutsOpen: false, attentionOpen: false, taskTrayOpen: false });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useUi.setState({ paletteOpen: false, shortcutsOpen: false, attentionOpen: false, taskTrayOpen: false });
  });

  it('打开后按权限列出命令，无权限命令不出现', async () => {
    signIn({ pluginsInstall: false });
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderPalette(<CommandPaletteHost locale="zh-CN" />);

    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    expect(await screen.findByText(zhCN.command.goOverview)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.command.goPlugins)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.runtime.restart)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.command.installPlugin)).toBeNull();
  });

  it('无插件权限时不请求插件列表也不显示插件命令', async () => {
    signIn({ pluginsView: false });
    const requested = stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderPalette(<CommandPaletteHost locale="zh-CN" />);

    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    expect(await screen.findByText(zhCN.command.goOverview)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.command.goPlugins)).toBeNull();
    expect(requested.filter((url) => url.includes('/plugins'))).toHaveLength(0);
  });

  it('方向键与 Enter 执行命令、关闭面板并跳转', async () => {
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderPalette(<CommandPaletteHost locale="zh-CN" />);

    await screen.findByRole('dialog');
    const input = await screen.findByRole('combobox');
    await userEvent.type(input, '前往总览');
    await userEvent.keyboard('{ArrowDown}{Enter}');

    await waitFor(() => expect(routerPush).toHaveBeenCalledWith('/zh-CN/overview/'));
    await waitFor(() => expect(useUi.getState().paletteOpen).toBe(false));
  });

  it('Esc 关闭面板', async () => {
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderPalette(<CommandPaletteHost locale="zh-CN" />);

    const dialog = await screen.findByRole('dialog');
    await userEvent.click(dialog);
    await userEvent.keyboard('{Escape}');

    await waitFor(() => expect(useUi.getState().paletteOpen).toBe(false));
  });

  it('列出应用、视图与浮层入口', async () => {
    signIn();
    stubApi([
      {
        path: '/plugins',
        body: { items: [{ ...PLUGIN_ROWS[0], state: 'enabled', publicPath: '/studio' }] },
      },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
    ]);
    renderPalette(<CommandPaletteHost locale="zh-CN" />);

    expect(await screen.findByText(zhCN.command.goApps)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.command.viewRuntimeMonitor)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.command.viewAccessAudits)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.command.openAttention)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.command.openTasks)).toBeInTheDocument();
    expect(screen.getAllByText('Demo').length).toBeGreaterThanOrEqual(2);
  });

  it('缺少访问与审计权限时不出现对应入口', async () => {
    signIn({ accessView: false, auditsView: false });
    stubApi([
      { path: '/plugins', body: PLUGIN_LIST },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
    ]);
    renderPalette(<CommandPaletteHost locale="zh-CN" />);

    expect(await screen.findByText(zhCN.command.goOverview)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.command.goAccess)).toBeNull();
    expect(screen.queryByText(zhCN.command.viewAccessUsers)).toBeNull();
    expect(screen.queryByText(zhCN.command.viewAccessAudits)).toBeNull();
  });
});
