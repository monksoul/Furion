import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AppWindowHost } from '@/components/apps/AppWindowHost';
import { renderTitleIcon } from '@/vendor/deskpane/DOMRenderer';
import type { PluginApp } from '@/lib/apps';
import {
  OBSERVE_LOGS_WINDOW_ID,
  PLUGIN_INSTALL_WINDOW_ID,
  RUNTIME_MONITOR_WINDOW_ID,
  createObserveLogsApp,
  createPluginInstallApp,
  createRuntimeMonitorApp,
} from '@/lib/app-window';
import { useAppWindows } from '@/stores/app-windows';
import { usePreferences } from '@/stores/preferences';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { jsonResponse, stubApi } from '../support/api';
import { HOST_MONITOR } from '../support/host-monitor';

const DEMO: PluginApp = {
  pluginId: 'demo',
  name: 'Demo',
  version: '1.0.0',
  iconUrl: null,
  installedAtUtc: null,
  url: '/furion/demo/',
};

const ACME: PluginApp = { ...DEMO, pluginId: 'acme', name: 'Acme', url: '/furion/acme/' };

const PLUGIN_ROWS = [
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
  {
    pluginId: 'acme',
    name: 'Acme',
    version: '1.0.0',
    state: 'enabled',
    source: 'installed',
    slot: 'plugin',
    shape: 'inProcess',
    system: false,
    iconUrl: null,
    publicPath: '/furion/acme',
  },
];

function windowElement(id: string): HTMLElement {
  const element = document.querySelector<HTMLElement>(`.dp-window[data-dp-id="${id}"]`);
  if (element === null) throw new Error(`window not found: ${id}`);
  return element;
}

function renderHost(): void {
  renderWithIntl(<AppWindowHost locale="zh-CN" />);
}

describe('应用视窗宿主', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    stubApi([
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
      { path: '/plugins', body: { items: PLUGIN_ROWS } },
      {
        path: '/apps/settings',
        body: { pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: {} },
      },
    ]);
    usePreferences.setState({ windowMode: true });
    useAppWindows.setState({ bounds: {} });
    useAppWindows.getState().closeAll();
  });

  afterEach(() => {
    usePreferences.setState({ windowMode: false });
    useAppWindows.setState({ bounds: {} });
    useAppWindows.getState().closeAll();
    resetConsoleSession();
    vi.unstubAllGlobals();
    window.localStorage.clear();
  });

  it('标题栏按钮按当前语言提供可访问名称', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const root = windowElement('demo');
    expect(root.querySelector('.dp-btn-min')?.getAttribute('aria-label')).toBe(zhCN.apps.windowMinimize);
    expect(root.querySelector('.dp-btn-max')?.getAttribute('aria-label')).toBe(zhCN.apps.windowMaximize);
    expect(root.querySelector('.dp-btn-close')?.getAttribute('aria-label')).toBe(zhCN.apps.windowClose);
  });

  it('双击标题栏最大化，再次双击还原', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const root = windowElement('demo');
    const header = root.querySelector<HTMLElement>('.dp-header');
    if (header === null) throw new Error('header not found');

    fireEvent.dblClick(header);
    expect(root.classList.contains('dp-maximized')).toBe(true);

    fireEvent.dblClick(header);
    expect(root.classList.contains('dp-maximized')).toBe(false);
  });

  it('最大化与还原时播放几何过渡动画', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const root = windowElement('demo');
    const toRect = (left: number, top: number, width: number, height: number): DOMRect => ({
      left,
      top,
      width,
      height,
      x: left,
      y: top,
      right: left + width,
      bottom: top + height,
      toJSON: () => ({}),
    });
    root.getBoundingClientRect = () =>
      root.classList.contains('dp-maximized') ? toRect(0, 0, 1200, 800) : toRect(120, 80, 900, 620);
    const animate = vi.fn((_frames: Array<{ transform: string }>, _options?: KeyframeAnimationOptions) => ({
      addEventListener: vi.fn(),
      cancel: vi.fn(),
    }));
    (root as unknown as { animate: typeof animate }).animate = animate;

    const header = root.querySelector<HTMLElement>('.dp-header');
    if (header === null) throw new Error('header not found');

    fireEvent.dblClick(header);
    expect(root.classList.contains('dp-maximized')).toBe(true);
    expect(animate).toHaveBeenCalledTimes(1);
    const maximizeFrames = animate.mock.calls[0]?.[0];
    expect(maximizeFrames?.[0]?.transform).toContain('translate(120px, 80px)');
    expect(maximizeFrames?.[0]?.transform).toContain('scale(0.75, 0.775)');
    expect(root.classList.contains('dp-bounds-animating')).toBe(true);

    fireEvent.dblClick(header);
    expect(root.classList.contains('dp-maximized')).toBe(false);
    expect(animate).toHaveBeenCalledTimes(2);
    const restoreFrames = animate.mock.calls[1]?.[0];
    expect(restoreFrames?.[0]?.transform).toContain('translate(-120px, -80px)');
    expect(restoreFrames?.[0]?.transform).toContain('scale(1.3333');
  });

  it('双击标题栏按钮不触发最大化切换', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const root = windowElement('demo');
    const maximizeButton = root.querySelector<HTMLButtonElement>('.dp-btn-max');
    if (maximizeButton === null) throw new Error('maximize button not found');

    fireEvent.dblClick(maximizeButton);
    expect(root.classList.contains('dp-maximized')).toBe(false);
  });

  it('点击同源 iframe 文档将对应窗口置顶并标记为聚焦', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    act(() => useAppWindows.getState().openApp(ACME));
    await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(2));

    expect(useAppWindows.getState().activePluginId).toBe('acme');
    const demoFrame = windowElement('demo').querySelector('iframe');
    if (demoFrame === null || demoFrame.contentDocument === null) throw new Error('iframe document not found');

    act(() => {
      demoFrame.contentDocument?.dispatchEvent(new Event('pointerdown', { bubbles: true }));
    });

    expect(useAppWindows.getState().activePluginId).toBe('demo');
    expect(Number(windowElement('demo').style.zIndex)).toBeGreaterThan(Number(windowElement('acme').style.zIndex));
  });

  it('点击页面其他区域清空窗口聚焦，再点窗口恢复聚焦', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    expect(useAppWindows.getState().activePluginId).toBe('demo');

    fireEvent.pointerDown(document.body);
    expect(useAppWindows.getState().activePluginId).toBeNull();

    fireEvent.pointerDown(windowElement('demo'));
    expect(useAppWindows.getState().activePluginId).toBe('demo');
  });

  it('拖动窗口后记录位置与大小', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const root = windowElement('demo');
    const host = document.querySelector<HTMLElement>('[data-app-windows-host]');
    if (host === null) throw new Error('host not found');
    Object.defineProperty(host, 'offsetWidth', { configurable: true, value: 1024 });
    Object.defineProperty(host, 'offsetHeight', { configurable: true, value: 768 });
    const header = root.querySelector<HTMLElement>('.dp-header');
    if (header === null) throw new Error('header not found');
    fireEvent.mouseDown(header, { clientX: 200, clientY: 100 });
    fireEvent.mouseMove(document, { clientX: 250, clientY: 140 });
    fireEvent.mouseUp(document);

    const bounds = useAppWindows.getState().bounds.demo;
    expect(bounds).toBeDefined();
    expect(bounds?.width).toBe(900);
    expect(bounds?.height).toBe(620);
  });

  it('再次打开时还原最后记录的位置与大小，未记录时保留默认位置', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    const first = windowElement('demo');
    expect(first.style.left).toBe('120px');
    expect(first.style.top).toBe('80px');

    act(() => {
      useAppWindows.getState().closeApp('demo');
      useAppWindows.getState().saveBounds('demo', { x: 150, y: 90, width: 640, height: 480 });
    });
    await waitFor(() => expect(document.querySelector('.dp-window')).toBeNull());

    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    const reopened = windowElement('demo');
    expect(reopened.style.left).toBe('150px');
    expect(reopened.style.top).toBe('90px');
    expect(reopened.style.width).toBe('640px');
    expect(reopened.style.height).toBe('480px');
  });

  it('为每个窗口渲染八方向缩放把手', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    expect(document.querySelectorAll('.dp-window .dp-resize-handle')).toHaveLength(8);
  });

  it('窗口标题、加载态、更多菜单与底部 dock 使用应用别名', async () => {
    stubApi([
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
      { path: '/plugins', body: { items: PLUGIN_ROWS } },
      {
        path: '/apps/settings',
        body: { pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: { demo: '规范化文档' } },
      },
    ]);
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    await waitFor(() => expect(windowElement('demo').querySelector('.dp-title')?.textContent).toBe('规范化文档'));
    expect(windowElement('demo').querySelector('iframe')?.title).toBe('规范化文档');
    expect(
      await screen.findByRole('button', { name: zhCN.apps.minimizeWindowFor.replace('{name}', '规范化文档') }),
    ).toBeInTheDocument();
    expect(
      await screen.findByRole('button', { name: zhCN.plugins.actions.moreFor.replace('{name}', '规范化文档') }),
    ).toBeInTheDocument();
    const overlay = windowElement('demo').querySelector<HTMLElement>('.dp-window-loading');
    if (overlay === null) throw new Error('loading overlay not found');
    expect(within(overlay).getByText('规范化文档')).toBeInTheDocument();
  });

  it('内置资源窗口直接渲染资源组件，并在插件同步后保留', async () => {
    stubApi([
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
      { path: '/plugins', body: { items: PLUGIN_ROWS } },
      {
        path: '/apps/settings',
        body: { pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: {} },
      },
      { path: '/host/monitor', body: HOST_MONITOR },
    ]);
    renderHost();
    act(() => useAppWindows.getState().openApp(createRuntimeMonitorApp('资源')));
    await waitFor(() =>
      expect(document.querySelector(`.dp-window[data-dp-id="${RUNTIME_MONITOR_WINDOW_ID}"]`)).not.toBeNull(),
    );

    expect(await screen.findByRole('heading', { name: zhCN.hostMonitor.overviewTitle })).toBeInTheDocument();
    expect(windowElement(RUNTIME_MONITOR_WINDOW_ID).querySelector('.dp-title')?.textContent).toBe('资源');
    expect(windowElement(RUNTIME_MONITOR_WINDOW_ID).querySelector('iframe')).toBeNull();
    expect(
      await screen.findByRole('button', { name: zhCN.apps.minimizeWindowFor.replace('{name}', '资源') }),
    ).toBeInTheDocument();
  });

  it('资源窗口刷新时不插入行内刷新提示，避免内容上下跳动', async () => {
    let monitorCalls = 0;
    const pending: (() => void)[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
        if (url.includes('/apps/settings')) {
          return Promise.resolve(
            jsonResponse({ pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: {} }),
          );
        }
        if (url.includes('/plugins')) {
          return Promise.resolve(jsonResponse({ items: PLUGIN_ROWS }));
        }
        if (url.includes('/host/monitor')) {
          monitorCalls += 1;
          if (monitorCalls === 1) return Promise.resolve(jsonResponse(HOST_MONITOR));
          return new Promise<Response>((resolve) => {
            pending.push(() => resolve(jsonResponse(HOST_MONITOR)));
          });
        }
        return Promise.resolve(jsonResponse({}, 404));
      }),
    );
    renderHost();
    act(() => useAppWindows.getState().openApp(createRuntimeMonitorApp('资源')));
    expect(await screen.findByRole('heading', { name: zhCN.hostMonitor.overviewTitle })).toBeInTheDocument();

    const root = windowElement(RUNTIME_MONITOR_WINDOW_ID);
    fireEvent.click(within(root).getByRole('button', { name: zhCN.common.refresh }));
    await waitFor(() => expect(pending.length).toBeGreaterThan(0));
    expect(within(root).queryByText(zhCN.common.refreshing)).toBeNull();
    expect(screen.queryByText(zhCN.common.refreshing)).toBeNull();

    for (const resolve of pending) resolve();
    await waitFor(() => expect(monitorCalls).toBeGreaterThanOrEqual(2));
  }, 60_000);

  it('内置日志窗口直接渲染日志组件并显示标题与 dock', async () => {
    stubApi([
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
      { path: '/plugins', body: { items: PLUGIN_ROWS } },
      {
        path: '/apps/settings',
        body: { pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: {} },
      },
      { path: '/observability/logs', body: { items: [], total: 0, page: 1, pageSize: 20 } },
    ]);
    renderHost();
    act(() => useAppWindows.getState().openApp(createObserveLogsApp('日志')));
    await waitFor(() =>
      expect(document.querySelector(`.dp-window[data-dp-id="${OBSERVE_LOGS_WINDOW_ID}"]`)).not.toBeNull(),
    );

    expect(await screen.findByText(zhCN.observe.noLogs)).toBeInTheDocument();
    expect(windowElement(OBSERVE_LOGS_WINDOW_ID).querySelector('.dp-title')?.textContent).toBe('日志');
    expect(windowElement(OBSERVE_LOGS_WINDOW_ID).querySelector('iframe')).toBeNull();
    expect(
      await screen.findByRole('button', { name: zhCN.apps.minimizeWindowFor.replace('{name}', '日志') }),
    ).toBeInTheDocument();
  });

  it('内置安装插件窗口渲染安装表单，取消后关闭窗口', async () => {
    stubApi([
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
      { path: '/plugins', body: { items: PLUGIN_ROWS } },
      {
        path: '/apps/settings',
        body: { pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: {} },
      },
    ]);
    renderHost();
    act(() => useAppWindows.getState().openApp(createPluginInstallApp('安装插件')));
    await waitFor(() =>
      expect(document.querySelector(`.dp-window[data-dp-id="${PLUGIN_INSTALL_WINDOW_ID}"]`)).not.toBeNull(),
    );

    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    expect(windowElement(PLUGIN_INSTALL_WINDOW_ID).querySelector('.dp-title')?.textContent).toBe('安装插件');
    expect(windowElement(PLUGIN_INSTALL_WINDOW_ID).querySelector('iframe')).toBeNull();
    expect(
      await screen.findByRole('button', { name: zhCN.apps.minimizeWindowFor.replace('{name}', '安装插件') }),
    ).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: zhCN.common.cancel }));
    await waitFor(() => expect(useAppWindows.getState().windows).toEqual([]));
    expect(document.querySelector(`.dp-window[data-dp-id="${PLUGIN_INSTALL_WINDOW_ID}"]`)).toBeNull();
  });

  it('关闭窗口时播放关闭动画并在结束后移除', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const root = windowElement('demo');
    root.style.animationName = 'dp-window-out';
    root.style.animationDuration = '120ms';
    const closeButton = root.querySelector<HTMLButtonElement>('.dp-btn-close');
    if (closeButton === null) throw new Error('close button not found');

    fireEvent.click(closeButton);
    expect(root.classList.contains('dp-closing')).toBe(true);
    expect(document.querySelector('.dp-window')).not.toBeNull();
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);

    fireEvent.animationEnd(root);
    await waitFor(() => expect(document.querySelector('.dp-window')).toBeNull());
    expect(useAppWindows.getState().windows).toEqual([]);
  });

  it('关闭所有动画期间不重建正在关闭的窗口', async () => {
    renderHost();
    act(() => {
      useAppWindows.getState().openApp(DEMO);
      useAppWindows.getState().openApp(ACME);
    });
    await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(2));

    const demoRoot = windowElement('demo');
    const acmeRoot = windowElement('acme');
    for (const root of [demoRoot, acmeRoot]) {
      root.style.animationName = 'dp-window-out';
      root.style.animationDuration = '120ms';
    }

    fireEvent.contextMenu(
      await screen.findByRole('button', { name: zhCN.apps.focusWindowFor.replace('{name}', 'Demo') }),
    );
    await userEvent.click(await screen.findByRole('menuitem', { name: zhCN.apps.closeAllWindows }));
    expect(demoRoot.classList.contains('dp-closing')).toBe(true);
    expect(acmeRoot.classList.contains('dp-closing')).toBe(true);

    fireEvent.animationEnd(demoRoot);
    expect(document.querySelectorAll('.dp-window')).toHaveLength(1);
    expect(windowElement('acme')).toBe(acmeRoot);
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['acme']);

    fireEvent.animationEnd(acmeRoot);
    await waitFor(() => expect(useAppWindows.getState().windows).toEqual([]));
    expect(document.querySelectorAll('.dp-window')).toHaveLength(0);
  });

  it('关闭动画期间重新打开同一应用时丢弃旧窗口', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const oldRoot = windowElement('demo');
    oldRoot.style.animationName = 'dp-window-out';
    oldRoot.style.animationDuration = '120ms';
    const closeButton = oldRoot.querySelector<HTMLButtonElement>('.dp-btn-close');
    if (closeButton === null) throw new Error('close button not found');
    fireEvent.click(closeButton);
    expect(oldRoot.classList.contains('dp-closing')).toBe(true);

    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelectorAll('.dp-window[data-dp-id="demo"]')).toHaveLength(1));
    const newRoot = windowElement('demo');
    expect(newRoot).not.toBe(oldRoot);
    expect(oldRoot.isConnected).toBe(false);

    fireEvent.animationEnd(oldRoot);
    expect(windowElement('demo')).toBe(newRoot);
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);
  });

  it('最小化与恢复时分别播放动画并在结束后完成切换', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const root = windowElement('demo');
    root.style.animationName = 'dp-window-minimize';
    root.style.animationDuration = '120ms';
    await userEvent.click(
      await screen.findByRole('button', { name: zhCN.apps.minimizeWindowFor.replace('{name}', 'Demo') }),
    );
    expect(root.classList.contains('dp-minimizing')).toBe(true);
    expect(root.classList.contains('dp-minimized')).toBe(false);
    expect(useAppWindows.getState().minimizedPluginIds).toEqual([]);

    fireEvent.animationEnd(root);
    await waitFor(() => expect(root.classList.contains('dp-minimized')).toBe(true));
    expect(root.classList.contains('dp-minimizing')).toBe(false);
    expect(useAppWindows.getState().minimizedPluginIds).toEqual(['demo']);

    root.style.animationName = 'dp-window-restore';
    await userEvent.click(
      await screen.findByRole('button', { name: zhCN.apps.restoreWindowFor.replace('{name}', 'Demo') }),
    );
    expect(root.classList.contains('dp-minimized')).toBe(false);
    expect(root.classList.contains('dp-restoring')).toBe(true);

    fireEvent.animationEnd(root);
    await waitFor(() => expect(root.classList.contains('dp-restoring')).toBe(false));
  });

  it('标题栏显示默认应用图标', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    const icon = document.querySelector('.dp-window .dp-title-icon');
    expect(icon).not.toBeNull();
    expect(icon?.querySelector('svg, img')).not.toBeNull();
  });

  it('标题栏图片图标与默认图标使用不同的尺寸样式类', () => {
    const icon = document.createElement('span');

    renderTitleIcon(icon, 'blob:custom-icon');
    expect(icon.classList.contains('dp-title-icon-image')).toBe(true);
    expect(icon.querySelector('img')).not.toBeNull();

    renderTitleIcon(icon, undefined);
    expect(icon.classList.contains('dp-title-icon-image')).toBe(false);
    expect(icon.querySelector('svg')).not.toBeNull();
  });

  it('窗口标题栏提供与顶栏一致的更多操作菜单', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const trigger = await screen.findByRole('button', {
      name: zhCN.plugins.actions.moreFor.replace('{name}', 'Demo'),
    });
    expect(trigger.closest('[data-dp-header-action]')).not.toBeNull();

    fireEvent.dblClick(trigger);
    expect(windowElement('demo').classList.contains('dp-maximized')).toBe(false);

    await userEvent.click(trigger);
    const menu = await screen.findByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.viewDetail })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: zhCN.common.refresh })).toBeInTheDocument();
    const openNew = within(menu).getByRole('menuitem', { name: zhCN.common.openInNewTab });
    expect(openNew.closest('a')).toHaveAttribute('href', '/furion/demo/');
    expect(openNew.closest('a')).toHaveAttribute('target', '_blank');
  });

  it('窗口 iframe 加载期间显示与非窗口模式一致的加载态', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const overlay = windowElement('demo').querySelector<HTMLElement>('.dp-window-loading');
    if (overlay === null) throw new Error('loading overlay not found');
    expect(await within(overlay).findByRole('progressbar', { name: zhCN.common.loading })).toBeInTheDocument();
    expect(within(overlay).getByText('Demo')).toBeInTheDocument();

    const iframe = windowElement('demo').querySelector('iframe');
    if (iframe === null) throw new Error('iframe not found');
    expect(iframe.classList.contains('dp-window-iframe-loading')).toBe(true);

    act(() => {
      fireEvent.load(iframe);
    });
    await waitFor(() => expect(overlay.childElementCount).toBe(0));
    expect(iframe.classList.contains('dp-window-iframe-loading')).toBe(false);
  });

  it('底部 dock 显示窗口图标，点击可最小化与还原', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const minimizeButton = await screen.findByRole('button', {
      name: zhCN.apps.minimizeWindowFor.replace('{name}', 'Demo'),
    });
    await userEvent.click(minimizeButton);
    expect(windowElement('demo').classList.contains('dp-minimized')).toBe(true);
    expect(useAppWindows.getState().minimizedPluginIds).toEqual(['demo']);

    const restoreButton = await screen.findByRole('button', {
      name: zhCN.apps.restoreWindowFor.replace('{name}', 'Demo'),
    });
    await userEvent.click(restoreButton);
    expect(windowElement('demo').classList.contains('dp-minimized')).toBe(false);
    expect(useAppWindows.getState().minimizedPluginIds).toEqual([]);
    expect(useAppWindows.getState().activePluginId).toBe('demo');
  });

  it('底部 dock 右键菜单支持查看详情、刷新、关闭、关闭其他与关闭所有', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    act(() => useAppWindows.getState().openApp(ACME));
    await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(2));

    const demoButton = await screen.findByRole('button', {
      name: zhCN.apps.focusWindowFor.replace('{name}', 'Demo'),
    });
    fireEvent.contextMenu(demoButton);
    expect(await screen.findByRole('menuitem', { name: zhCN.plugins.actions.viewDetail })).toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: zhCN.common.refresh })).toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: zhCN.common.close })).toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: zhCN.apps.closeAllWindows })).toBeInTheDocument();

    await userEvent.click(screen.getByRole('menuitem', { name: zhCN.apps.closeOtherWindows }));
    await waitFor(() => expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']));
    expect(useAppWindows.getState().activePluginId).toBe('demo');

    const closeAllButton = await screen.findByRole('button', {
      name: zhCN.apps.minimizeWindowFor.replace('{name}', 'Demo'),
    });
    fireEvent.contextMenu(closeAllButton);
    await userEvent.click(await screen.findByRole('menuitem', { name: zhCN.apps.closeAllWindows }));
    await waitFor(() => expect(useAppWindows.getState().windows).toEqual([]));
    expect(document.querySelector('[data-app-window-dock]')).not.toBeNull();
    expect(screen.getByRole('button', { name: zhCN.commandBar.appLauncher })).toBeInTheDocument();
  });

  it('底部 dock 右键菜单支持最小化所有', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    act(() => useAppWindows.getState().openApp(ACME));
    await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(2));

    const demoButton = await screen.findByRole('button', {
      name: zhCN.apps.focusWindowFor.replace('{name}', 'Demo'),
    });
    fireEvent.contextMenu(demoButton);
    const minimizeAll = await screen.findByRole('menuitem', { name: zhCN.apps.minimizeAllWindows });
    await userEvent.click(minimizeAll);

    await waitFor(() => expect(useAppWindows.getState().minimizedPluginIds).toEqual(['demo', 'acme']));
    expect(useAppWindows.getState().activePluginId).toBeNull();
    expect(
      await screen.findByRole('button', { name: zhCN.apps.restoreWindowFor.replace('{name}', 'Demo') }),
    ).toBeInTheDocument();
    expect(
      await screen.findByRole('button', { name: zhCN.apps.restoreWindowFor.replace('{name}', 'Acme') }),
    ).toBeInTheDocument();
  });

  it('缩放窗口时在宿主上标记交互态并屏蔽所有窗口 iframe 指针事件', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    act(() => useAppWindows.getState().openApp(ACME));
    await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(2));

    const host = document.querySelector<HTMLElement>('[data-app-windows-host]');
    if (host === null) throw new Error('host not found');
    const root = windowElement('acme');
    root.getBoundingClientRect = () =>
      ({
        x: 0,
        y: 0,
        left: 0,
        top: 0,
        width: 600,
        height: 500,
        right: 600,
        bottom: 500,
        toJSON: () => ({}),
      }) as DOMRect;

    fireEvent.mouseDown(root, { clientX: 598, clientY: 498 });
    expect(root.classList.contains('dp-interacting')).toBe(true);
    expect(host.classList.contains('dp-interaction-active')).toBe(true);

    fireEvent.mouseMove(document, { clientX: 650, clientY: 550 });
    fireEvent.mouseUp(document);
    expect(root.classList.contains('dp-interacting')).toBe(false);
    expect(host.classList.contains('dp-interaction-active')).toBe(false);
  });

  it('吸附到右侧后再拖出标题栏恢复吸附前的尺寸', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());

    const host = document.querySelector<HTMLElement>('[data-app-windows-host]');
    if (host === null) throw new Error('host not found');
    const root = windowElement('demo');
    Object.defineProperty(host, 'offsetWidth', { configurable: true, value: 1024 });
    Object.defineProperty(host, 'offsetHeight', { configurable: true, value: 768 });
    host.getBoundingClientRect = () =>
      ({
        x: 0,
        y: 0,
        left: 0,
        top: 0,
        width: 1024,
        height: 768,
        right: 1024,
        bottom: 768,
        toJSON: () => ({}),
      }) as DOMRect;
    root.getBoundingClientRect = () => {
      const left = parseFloat(root.style.left) || 0;
      const top = parseFloat(root.style.top) || 0;
      const width = parseFloat(root.style.width) || 0;
      const height = parseFloat(root.style.height) || 0;
      return {
        x: left,
        y: top,
        left,
        top,
        width,
        height,
        right: left + width,
        bottom: top + height,
        toJSON: () => ({}),
      } as DOMRect;
    };

    const header = root.querySelector<HTMLElement>('.dp-header');
    if (header === null) throw new Error('header not found');
    const animate = vi.fn((_frames: Array<{ transform: string }>, _options?: KeyframeAnimationOptions) => ({
      addEventListener: vi.fn(),
      cancel: vi.fn(),
    }));
    (root as unknown as { animate: typeof animate }).animate = animate;

    fireEvent.mouseDown(header, { clientX: 200, clientY: 100 });
    fireEvent.mouseMove(document, { clientX: 1020, clientY: 100 });
    fireEvent.mouseUp(document);
    expect(parseFloat(root.style.width)).toBe(512);
    expect(parseFloat(root.style.height)).toBe(768);
    expect(animate).toHaveBeenCalledTimes(1);
    const snapFrames = animate.mock.calls[0]?.[0];
    expect(snapFrames?.[0]?.transform).toMatch(/^translate\(/);
    expect(snapFrames?.[1]?.transform).toBe('translate(0px, 0px) scale(1, 1)');
    expect(root.classList.contains('dp-bounds-animating')).toBe(true);

    await new Promise((resolve) => setTimeout(resolve, 25));
    fireEvent.mouseDown(header, { clientX: 700, clientY: 15 });
    fireEvent.mouseMove(document, { clientX: 400, clientY: 15 });
    fireEvent.mouseUp(document);
    expect(parseFloat(root.style.width)).toBe(900);
    expect(parseFloat(root.style.height)).toBe(620);
    expect(animate).toHaveBeenCalledTimes(1);
    expect(root.classList.contains('dp-bounds-animating')).toBe(false);
  });
});
