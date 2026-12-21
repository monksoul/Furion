import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AttentionDrawer } from '@/components/shell/AttentionDrawer';
import { CommandBar } from '@/components/shell/CommandBar';
import { CommandPaletteHost } from '@/components/shell/CommandPaletteHost';
import { GlobalRail } from '@/components/shell/GlobalRail';
import { ShortcutsDialog } from '@/components/shell/ShortcutsDialog';
import { TaskTray } from '@/components/shell/TaskTray';
import { useKeyboardShortcuts } from '@/hooks/use-keyboard-shortcuts';
import { LocationProvider } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { usePreferences } from '@/stores/preferences';
import { useAppWindows } from '@/stores/app-windows';
import { useTasks, type TaskRecord } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, NOW_UTC, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const routerPush = vi.hoisted(() => vi.fn());
vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: routerPush }),
  usePathname: () => '/zh-CN/plugins/',
}));

vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, goToQueryUrl: vi.fn() };
});

const PLUGIN_LIST = { items: [] };

const ATTENTION_ROUTES = [
  { path: '/plugins/pending-restarts', body: [{ pluginId: 'pending-demo', version: '2.0.0', reason: 'upgrade' }] },
  { path: '/plugins/pending-cleanup', body: [] },
  { path: '/plugins/cleanup-dead-letters', body: [] },
  { path: '/plugins/residue', body: [{ pluginId: 'residue-demo', status: 'restart-pending', staleBackup: false }] },
  {
    path: '/health/plugins',
    body: { items: [{ pluginId: 'health-demo', status: 'unhealthy', checkedAtUtc: NOW_UTC, checks: [] }] },
  },
];

function resetShell(): void {
  useUi.setState({
    paletteOpen: false,
    shortcutsOpen: false,
    attentionOpen: false,
    taskTrayOpen: false,
    isRefreshingAll: false,
  });
  useTasks.setState({ tasks: [] });
}

function task(overrides: Partial<TaskRecord>): TaskRecord {
  return {
    id: 'task-1',
    kind: 'install',
    targetId: 'demo',
    targetLabel: 'Demo',
    status: 'running',
    stage: 'stage.uploading',
    startedAt: 0,
    finishedAt: null,
    error: null,
    trust: null,
    identity: null,
    resultPlugins: [],
    resultState: null,
    receipt: null,
    versionBefore: null,
    options: {},
    file: null,
    canCancel: false,
    ...overrides,
  };
}

describe('覆盖层层级', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    resetShell();
    vi.mocked(goToQueryUrl).mockClear();
    routerPush.mockClear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    resetShell();
  });

  it('打开一个覆盖层会关闭其它覆盖层，同时只打开一个模态', async () => {
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(
      <>
        <CommandPaletteHost locale="zh-CN" />
        <ShortcutsDialog />
      </>,
    );

    act(() => {
      useUi.getState().setPaletteOpen(true);
    });
    await waitFor(() => expect(document.querySelectorAll('dialog[open]')).toHaveLength(1));

    act(() => {
      useUi.getState().setShortcutsOpen(true);
    });
    expect(useUi.getState().paletteOpen).toBe(false);
    expect(useUi.getState().shortcutsOpen).toBe(true);
    await waitFor(() => expect(document.querySelectorAll('dialog[open]')).toHaveLength(1));
    expect(await screen.findByRole('heading', { name: zhCN.shortcuts.title })).toBeInTheDocument();
  });

  it('命令面板打开时快捷键帮助不会同时成为模态', async () => {
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(
      <>
        <CommandPaletteHost locale="zh-CN" />
        <ShortcutsDialog />
      </>,
    );
    act(() => {
      useUi.getState().setPaletteOpen(true);
    });
    await screen.findByRole('combobox');

    act(() => {
      window.dispatchEvent(new KeyboardEvent('keydown', { key: '?', bubbles: true }));
    });

    expect(useUi.getState().shortcutsOpen).toBe(false);
    expect(useUi.getState().paletteOpen).toBe(true);
    expect(document.querySelectorAll('dialog[open]')).toHaveLength(1);
  });

  it('任务托盘与命令面板不同时成为模态', async () => {
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(
      <>
        <CommandPaletteHost locale="zh-CN" />
        <TaskTray locale="zh-CN" />
      </>,
    );

    act(() => {
      useUi.getState().setTaskTrayOpen(true);
    });
    await waitFor(() => expect(document.querySelectorAll('dialog[open]')).toHaveLength(1));

    act(() => {
      useUi.getState().setPaletteOpen(true);
    });
    expect(useUi.getState().taskTrayOpen).toBe(false);
    expect(useUi.getState().paletteOpen).toBe(true);
    await waitFor(() => expect(document.querySelectorAll('dialog[open]')).toHaveLength(1), { timeout: 3000 });
  });

  it('命令面板键盘路径：输入、上下键、Enter 执行并关闭', async () => {
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(<CommandPaletteHost locale="zh-CN" />);
    act(() => {
      useUi.getState().setPaletteOpen(true);
    });

    const input = await screen.findByRole('combobox');
    await userEvent.type(input, '前往总览');
    await userEvent.keyboard('{ArrowDown}{Enter}');

    await waitFor(() => expect(routerPush).toHaveBeenCalledWith('/zh-CN/overview/'));
    await waitFor(() => expect(useUi.getState().paletteOpen).toBe(false));
  });
});

describe('快捷键与焦点归还', () => {
  function ShortcutProbe() {
    useKeyboardShortcuts({ locale: 'zh-CN' });
    return <input aria-label="shortcut-probe" />;
  }

  beforeEach(() => {
    applyTestTokens();
    signIn();
    resetShell();
  });

  afterEach(() => {
    resetConsoleSession();
    resetShell();
  });

  it('输入框内不劫持单键与组合键快捷键', async () => {
    renderWithIntl(<ShortcutProbe />);
    const input = screen.getByLabelText('shortcut-probe');

    await userEvent.click(input);
    await userEvent.type(input, '?');
    await userEvent.keyboard('{Control>}k{/Control}');

    expect(useUi.getState().shortcutsOpen).toBe(false);
    expect(useUi.getState().paletteOpen).toBe(false);
  });

  it('输入框外 ? 打开快捷键帮助、/ 在没有搜索目标时回退到命令面板', async () => {
    renderWithIntl(<ShortcutProbe />);

    await userEvent.keyboard('?');
    expect(useUi.getState().shortcutsOpen).toBe(true);

    act(() => {
      useUi.getState().setShortcutsOpen(false);
    });
    await userEvent.keyboard('/');
    expect(useUi.getState().paletteOpen).toBe(true);
  });

  it('Esc 关闭命令面板并把焦点还给触发元素', async () => {
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    function Trigger() {
      return (
        <>
          <button type="button" onClick={() => useUi.getState().setPaletteOpen(true)}>
            open-palette
          </button>
          <CommandPaletteHost locale="zh-CN" />
        </>
      );
    }
    renderWithIntl(<Trigger />);
    const trigger = screen.getByRole('button', { name: 'open-palette' });

    await userEvent.click(trigger);
    await screen.findByRole('combobox');
    await userEvent.keyboard('{Escape}');

    await waitFor(() => expect(useUi.getState().paletteOpen).toBe(false));
    await waitFor(() => expect(trigger).toHaveFocus());
  });
});

describe('任务托盘', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    resetShell();
  });

  afterEach(() => {
    resetConsoleSession();
    resetShell();
  });

  it('显示任务计数，且只给上传与重启任务取消按钮', async () => {
    useTasks.setState({
      tasks: [
        task({ id: 'upload', kind: 'install', status: 'running', canCancel: true, file: new File(['x'], 'demo.fpkg') }),
        task({ id: 'lifecycle', kind: 'disable', status: 'running', canCancel: false }),
        task({ id: 'restart', kind: 'restart', targetId: null, targetLabel: 'host', status: 'waiting' }),
        task({ id: 'done', kind: 'enable', status: 'success', canCancel: false }),
      ],
    });
    useUi.setState({ taskTrayOpen: true });
    renderWithIntl(<TaskTray locale="zh-CN" />);

    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText(/4 个任务/)).toBeInTheDocument();
    expect(within(dialog).getByText(zhCN.task.cancelHint)).toBeInTheDocument();
    expect(within(dialog).getAllByRole('button', { name: zhCN.task.cancel })).toHaveLength(2);
  });

  it('清除已完成只保留仍需关注的任务，空态显示说明', async () => {
    useTasks.setState({
      tasks: [task({ id: 'done', status: 'success' }), task({ id: 'active', status: 'waiting' })],
    });
    useUi.setState({ taskTrayOpen: true });
    const view = renderWithIntl(<TaskTray locale="zh-CN" />);
    const dialog = await screen.findByRole('dialog');

    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.task.clearFinished }));
    expect(useTasks.getState().tasks.map((entry) => entry.id)).toEqual(['active']);

    view.unmount();
    useTasks.setState({ tasks: [] });
    useUi.setState({ taskTrayOpen: true });
    renderWithIntl(<TaskTray locale="zh-CN" />);
    expect(await screen.findByText(zhCN.task.empty)).toBeInTheDocument();
  });
});

describe('待处理抽屉动作分发', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    resetShell();
    vi.mocked(goToQueryUrl).mockClear();
    stubApi(ATTENTION_ROUTES);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    resetShell();
  });

  it('健康与残留给出诊断动作，待重启额外给出重启入口', async () => {
    useUi.setState({ attentionOpen: true });
    renderWithIntl(<AttentionDrawer locale="zh-CN" />);

    expect(await screen.findByRole('button', { name: zhCN.plugins.attention.openHealthDetail })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.attention.viewResidueDiagnostics })).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: zhCN.plugins.attention.restartNow })).toHaveLength(1);
  });

  it('重启入口先关抽屉再打开重启确认框', async () => {
    useUi.setState({ attentionOpen: true });
    renderWithIntl(<AttentionDrawer locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.plugins.attention.restartNow }));

    expect(await screen.findByText(zhCN.runtime.restartTitle)).toBeInTheDocument();
    expect(useUi.getState().attentionOpen).toBe(false);
    expect(useUi.getState().taskTrayOpen).toBe(false);
    expect(vi.mocked(goToQueryUrl)).not.toHaveBeenCalled();
  });

  it('待重启条目默认动作跳转到插件待处理视图', async () => {
    useUi.setState({ attentionOpen: true });
    renderWithIntl(<AttentionDrawer locale="zh-CN" />);

    const buttons = await screen.findAllByRole('button', { name: zhCN.plugins.attention.viewPending });
    await userEvent.click(buttons[0] as HTMLElement);

    expect(vi.mocked(goToQueryUrl)).toHaveBeenCalledWith('/zh-CN/plugins/?view=attention');
    expect(useUi.getState().attentionOpen).toBe(false);
  });

  it('抽屉底部打开全部待处理并关闭抽屉', async () => {
    useUi.setState({ attentionOpen: true });
    renderWithIntl(<AttentionDrawer locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.attention.viewAll }));

    expect(vi.mocked(goToQueryUrl)).toHaveBeenCalledWith('/zh-CN/plugins/?view=attention');
    expect(useUi.getState().attentionOpen).toBe(false);
  });

  it('关闭抽屉后焦点回到触发元素', async () => {
    function Trigger() {
      return (
        <>
          <button type="button" onClick={() => useUi.getState().setAttentionOpen(true)}>
            open-pending
          </button>
          <AttentionDrawer locale="zh-CN" />
        </>
      );
    }
    renderWithIntl(<Trigger />);
    const trigger = screen.getByRole('button', { name: 'open-pending' });

    await userEvent.click(trigger);
    await screen.findByRole('dialog');
    await userEvent.keyboard('{Escape}');

    await waitFor(() => expect(useUi.getState().attentionOpen).toBe(false));
    await waitFor(() => expect(trigger).toHaveFocus());
  });
});

describe('外壳顶栏与一级导航', () => {
  const SHELL_ROUTES = [
    { path: '/plugins/pending-restarts', body: [{ pluginId: 'demo', version: '1.0.0', reason: 'upgrade' }] },
    { path: '/plugins/pending-cleanup', body: [] },
    { path: '/plugins/cleanup-dead-letters', body: [] },
    { path: '/plugins/residue', body: [] },
    {
      path: '/plugins',
      body: {
        items: [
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
        ],
      },
    },
    { path: '/health/plugins', body: { items: [] } },
    { path: '/health', body: { status: 'healthy', totalDurationMs: 1, checks: [] } },
  ];

  beforeEach(() => {
    applyTestTokens();
    signIn();
    resetShell();
    stubApi(SHELL_ROUTES);
    window.history.replaceState({}, '', '/zh-CN/plugins/?view=detail&id=demo');
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    resetShell();
    usePreferences.setState({ railCollapsed: false, windowMode: false });
    useAppWindows.getState().closeAll();
    window.history.replaceState({}, '', '/');
  });

  it('顶栏显示产品名与版本标签，并提供命令、刷新、语言与账户控制', async () => {
    renderWithIntl(
      <LocationProvider>
        <CommandBar locale="zh-CN" />
      </LocationProvider>,
    );

    expect(await screen.findByText(zhCN.app.name)).toBeInTheDocument();
    expect(screen.getByText(zhCN.app.edition)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.rail.plugins)).toBeNull();
    expect(screen.queryByText('Demo')).toBeNull();
    expect(screen.getByRole('button', { name: zhCN.commandBar.search })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.refresh })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.commandBar.theme })).toBeNull();
    expect(screen.getByRole('button', { name: zhCN.commandBar.language })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: zhCN.plugins.attention.title + ' 1' })).toBeInTheDocument();
  });

  it('在应用 iframe 中显示更多操作图标', async () => {
    window.history.replaceState({}, '', '/zh-CN/apps/?app=demo');
    renderWithIntl(
      <LocationProvider>
        <CommandBar locale="zh-CN" />
      </LocationProvider>,
    );

    expect(await screen.findByRole('button', { name: /更多操作/ })).toBeInTheDocument();
  });

  it('离开应用 iframe 时不显示更多操作图标', async () => {
    window.history.replaceState({}, '', '/zh-CN/apps/');
    renderWithIntl(
      <LocationProvider>
        <CommandBar locale="zh-CN" />
      </LocationProvider>,
    );

    expect(await screen.findByText(zhCN.app.name)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /更多操作/ })).toBeNull();
  });

  it('视窗模式不显示顶栏更多操作，由窗口标题栏菜单承担', async () => {
    const app = {
      pluginId: 'demo',
      name: 'Demo',
      version: '1.0.0',
      iconUrl: null,
      installedAtUtc: null,
      url: '/furion/demo/',
    };
    usePreferences.setState({ windowMode: true });
    useAppWindows.setState({ windows: [app], activePluginId: 'demo' });
    window.history.replaceState({}, '', '/zh-CN/apps/');
    renderWithIntl(
      <LocationProvider>
        <CommandBar locale="zh-CN" />
      </LocationProvider>,
    );

    expect(await screen.findByText(zhCN.app.name)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /更多操作/ })).toBeNull();
  });

  it('视窗模式在插件工作区也不显示顶栏更多操作', async () => {
    const app = {
      pluginId: 'demo',
      name: 'Demo',
      version: '1.0.0',
      iconUrl: null,
      installedAtUtc: null,
      url: '/furion/demo/',
    };
    usePreferences.setState({ windowMode: true });
    useAppWindows.setState({ windows: [app], activePluginId: 'demo' });
    window.history.replaceState({}, '', '/zh-CN/plugins/');
    renderWithIntl(
      <LocationProvider>
        <CommandBar locale="zh-CN" />
      </LocationProvider>,
    );

    expect(await screen.findByText(zhCN.app.name)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /更多操作/ })).toBeNull();
  });

  it('账户入口只显示头像，用户名作为下拉首项且不可点击', async () => {
    renderWithIntl(
      <LocationProvider>
        <CommandBar locale="zh-CN" />
      </LocationProvider>,
    );

    const trigger = await screen.findByRole('button', { name: 'Furion Admin' });
    expect(trigger).toHaveAttribute('aria-label', 'Furion Admin');

    await userEvent.click(trigger);
    const items = within(await screen.findByRole('menu')).getAllByRole('menuitem');
    expect(items[0]).toHaveAccessibleName('Furion Admin');
    expect(items[0]).toHaveAttribute('aria-disabled', 'true');
  });

  it('顶栏提供应用与管理两个一级入口', async () => {
    renderWithIntl(
      <LocationProvider>
        <CommandBar locale="zh-CN" />
      </LocationProvider>,
    );

    const apps = await screen.findByRole('link', { name: zhCN.rail.apps });
    expect(apps).toHaveAttribute('href', '/zh-CN/apps/');
    const management = screen.getByRole('link', { name: zhCN.rail.management });
    expect(management).toHaveAttribute('aria-current', 'page');
  });

  it('窄屏保留命令入口与产品名，语言与刷新收进账户菜单', async () => {
    vi.stubGlobal('matchMedia', (query: string) => ({
      matches: false,
      media: query,
      onchange: null,
      addEventListener: () => {},
      removeEventListener: () => {},
      addListener: () => {},
      removeListener: () => {},
      dispatchEvent: () => false,
    }));
    renderWithIntl(
      <LocationProvider>
        <CommandBar locale="zh-CN" />
      </LocationProvider>,
    );

    expect(await screen.findByText(zhCN.app.brandShort)).toBeInTheDocument();
    expect(screen.getByText(zhCN.app.edition)).toBeInTheDocument();
    expect(screen.queryByText('Demo')).toBeNull();
    expect(screen.getByRole('button', { name: zhCN.commandBar.search })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.commandBar.theme })).toBeNull();
    expect(screen.queryByRole('button', { name: zhCN.commandBar.language })).toBeNull();

    await userEvent.click(await screen.findByRole('button', { name: 'Furion Admin' }));
    expect(await screen.findByRole('menuitem', { name: zhCN.common.refresh })).toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: zhCN.commandBar.themeLight })).toBeNull();
    expect(screen.getByRole('menuitem', { name: zhCN.commandBar.languageEn })).toBeInTheDocument();
  });

  it('一级导航只列六个工作域，不含帮助与待处理入口', async () => {
    renderWithIntl(<GlobalRail locale="zh-CN" />);

    for (const label of [
      zhCN.rail.overview,
      zhCN.rail.plugins,
      zhCN.rail.runtime,
      zhCN.rail.observe,
      zhCN.rail.account,
      zhCN.rail.about,
    ]) {
      expect(await screen.findByRole('link', { name: label })).toBeInTheDocument();
    }
    expect(screen.queryByRole('button', { name: new RegExp(zhCN.plugins.attention.title) })).toBeNull();
    expect(screen.queryByRole('button', { name: '帮助' })).toBeNull();
  });

  it('应用模式左侧只列运行中插件，返回管理后恢复工作区菜单', async () => {
    stubApi([
      {
        path: '/plugins',
        body: {
          items: [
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
              publicPath: '/furion/demo',
            },
          ],
        },
      },
      { path: '/health', body: { status: 'healthy', totalDurationMs: 1, checks: [] } },
    ]);
    window.history.replaceState({}, '', '/zh-CN/apps/?app=demo');
    const { unmount } = renderWithIntl(
      <LocationProvider>
        <GlobalRail locale="zh-CN" />
      </LocationProvider>,
    );

    const link = await screen.findByRole('link', { name: 'Demo' });
    expect(link).toHaveAttribute('href', '/zh-CN/apps/?app=demo');
    expect(link).toHaveAttribute('aria-current', 'page');
    expect(screen.getByText(zhCN.rail.appsSection)).toBeInTheDocument();
    expect(screen.getByText(zhCN.rail.plugins)).toBeInTheDocument();
    const sectionOverview = screen.getByRole('link', { name: zhCN.rail.appsOverview });
    expect(sectionOverview).not.toHaveAttribute('aria-current', 'page');
    expect(sectionOverview).toHaveAttribute('href', '/zh-CN/apps/');
    expect(screen.queryByRole('link', { name: zhCN.rail.plugins })).toBeNull();
    unmount();

    window.history.replaceState({}, '', '/zh-CN/plugins/');
    renderWithIntl(
      <LocationProvider>
        <GlobalRail locale="zh-CN" />
      </LocationProvider>,
    );
    expect(await screen.findByRole('link', { name: zhCN.rail.overview })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Demo' })).toBeNull();
  });

  it('多窗视图下应用左侧导航只保留总览', async () => {
    usePreferences.setState({ windowMode: true });
    window.history.replaceState({}, '', '/zh-CN/apps/');
    renderWithIntl(
      <LocationProvider>
        <GlobalRail locale="zh-CN" />
      </LocationProvider>,
    );

    expect(await screen.findByRole('link', { name: zhCN.rail.appsOverview })).toBeInTheDocument();
    expect(screen.getByText(zhCN.rail.appsSection)).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Demo' })).toBeNull();
    expect(screen.queryByText(zhCN.rail.plugins)).toBeNull();
    expect(screen.queryByRole('link', { name: zhCN.common.openPlugins })).toBeNull();
  });

  it('应用模式没有可用应用时引导打开插件工作区', async () => {
    stubApi([
      { path: '/plugins', body: { items: [] } },
      { path: '/health', body: { status: 'healthy', totalDurationMs: 1, checks: [] } },
    ]);
    window.history.replaceState({}, '', '/zh-CN/apps/');
    renderWithIntl(
      <LocationProvider>
        <GlobalRail locale="zh-CN" />
      </LocationProvider>,
    );

    const install = await screen.findByRole('link', { name: zhCN.common.openPlugins });
    expect(install).toHaveAttribute('href', '/zh-CN/plugins/');
    expect(screen.getByText(zhCN.rail.appsSection)).toBeInTheDocument();
    expect(screen.getByText(zhCN.rail.plugins)).toBeInTheDocument();
    const sectionOverview = screen.getByRole('link', { name: zhCN.rail.appsOverview });
    expect(sectionOverview).toHaveAttribute('href', '/zh-CN/apps/');
    expect(sectionOverview).toHaveAttribute('aria-current', 'page');
  });

  it('折叠后切换折叠按钮文案', async () => {
    usePreferences.setState({ railCollapsed: true });
    renderWithIntl(<GlobalRail locale="zh-CN" />);

    expect(await screen.findByRole('button', { name: zhCN.rail.expand })).toBeInTheDocument();
  });
});

describe('快捷键帮助', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    resetShell();
  });

  afterEach(() => {
    resetConsoleSession();
    resetShell();
  });

  it('列出实现里真实存在的全部快捷键', async () => {
    useUi.setState({ shortcutsOpen: true });
    renderWithIntl(<ShortcutsDialog />);
    const dialog = await screen.findByRole('dialog');
    const labels = [
      zhCN.shortcuts.palette,
      zhCN.shortcuts.search,
      zhCN.shortcuts.close,
      zhCN.shortcuts.help,
      zhCN.shortcuts.overview,
      zhCN.shortcuts.plugins,
      zhCN.shortcuts.runtime,
      zhCN.shortcuts.observe,
    ];
    for (const label of labels) {
      expect(within(dialog).getByText(label)).toBeInTheDocument();
    }
    expect(within(dialog).getByText(zhCN.shortcuts.chordHint)).toBeInTheDocument();
  });
});
