import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AppWindowHost } from '@/components/apps/AppWindowHost';
import type { PluginApp } from '@/lib/apps';
import { useAppWindows } from '@/stores/app-windows';
import { usePreferences } from '@/stores/preferences';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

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
    stubApi([{ path: '/plugins', body: { items: PLUGIN_ROWS } }]);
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

  it('标题栏显示默认应用图标', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelector('.dp-window')).not.toBeNull());
    const icon = document.querySelector('.dp-window .dp-title-icon');
    expect(icon).not.toBeNull();
    expect(icon?.querySelector('svg, img')).not.toBeNull();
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
    expect(iframe.style.visibility).toBe('hidden');

    act(() => {
      fireEvent.load(iframe);
    });
    await waitFor(() => expect(overlay.childElementCount).toBe(0));
    expect(iframe.style.visibility).toBe('visible');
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
    expect(document.querySelector('[data-app-window-dock]')).toBeNull();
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

    fireEvent.mouseDown(header, { clientX: 200, clientY: 100 });
    fireEvent.mouseMove(document, { clientX: 1020, clientY: 100 });
    fireEvent.mouseUp(document);
    expect(parseFloat(root.style.width)).toBe(512);
    expect(parseFloat(root.style.height)).toBe(768);

    await new Promise((resolve) => setTimeout(resolve, 25));
    fireEvent.mouseDown(header, { clientX: 700, clientY: 15 });
    fireEvent.mouseMove(document, { clientX: 400, clientY: 15 });
    fireEvent.mouseUp(document);
    expect(parseFloat(root.style.width)).toBe(900);
    expect(parseFloat(root.style.height)).toBe(620);
  });
});
