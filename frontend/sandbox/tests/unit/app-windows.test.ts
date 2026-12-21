import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useAppWindows } from '@/stores/app-windows';
import { usePreferences } from '@/stores/preferences';
import {
  openApp,
  createRuntimeMonitorApp,
  createObserveLogsApp,
  RUNTIME_MONITOR_WINDOW_ID,
  OBSERVE_LOGS_WINDOW_ID,
} from '@/lib/app-window';
import { syncAppWindowsWithPlugins } from '@/lib/window-sync';
import type { PluginApp } from '@/lib/apps';

const DEMO: PluginApp = {
  pluginId: 'demo',
  name: 'Demo',
  version: '1.0.0',
  iconUrl: null,
  installedAtUtc: null,
  url: '/furion/demo/',
};

const ACME: PluginApp = { ...DEMO, pluginId: 'acme', name: 'Acme', url: '/furion/acme/' };

describe('应用多窗口状态', () => {
  beforeEach(() => {
    useAppWindows.setState({ bounds: {} });
    useAppWindows.getState().closeAll();
    usePreferences.setState({ windowMode: false });
  });

  it('打开应用加入窗口列表并产生打开请求', () => {
    useAppWindows.getState().openApp(DEMO);
    const state = useAppWindows.getState();
    expect(state.windows.map((item) => item.pluginId)).toEqual(['demo']);
    expect(state.activePluginId).toBe('demo');
    expect(state.openRequest?.app.pluginId).toBe('demo');
    expect(state.openRequest?.sequence).toBe(1);
  });

  it('重复打开同一应用不重复入列但递增请求序号', () => {
    useAppWindows.getState().openApp(DEMO);
    useAppWindows.getState().openApp(DEMO);
    const state = useAppWindows.getState();
    expect(state.windows).toHaveLength(1);
    expect(state.openRequest?.sequence).toBe(2);
  });

  it('可打开多个应用并按标识关闭', () => {
    useAppWindows.getState().openApp(DEMO);
    useAppWindows.getState().openApp(ACME);
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo', 'acme']);
    expect(useAppWindows.getState().activePluginId).toBe('acme');
    useAppWindows.getState().closeApp('acme');
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);
    expect(useAppWindows.getState().activePluginId).toBeNull();
    useAppWindows.getState().closeApp('demo');
    expect(useAppWindows.getState().windows).toEqual([]);
  });

  it('可更新或清空当前焦点窗口', () => {
    useAppWindows.getState().openApp(DEMO);
    useAppWindows.getState().setActivePluginId(null);
    expect(useAppWindows.getState().activePluginId).toBeNull();
    useAppWindows.getState().setActivePluginId('demo');
    expect(useAppWindows.getState().activePluginId).toBe('demo');
  });

  it('关闭未聚焦窗口不影响当前焦点', () => {
    useAppWindows.getState().openApp(DEMO);
    useAppWindows.getState().openApp(ACME);
    useAppWindows.getState().closeApp('demo');
    expect(useAppWindows.getState().activePluginId).toBe('acme');
  });

  it('关闭全部清空窗口与请求', () => {
    useAppWindows.getState().openApp(DEMO);
    useAppWindows.getState().closeAll();
    const state = useAppWindows.getState();
    expect(state.windows).toEqual([]);
    expect(state.openRequest).toBeNull();
  });

  it('记住、删除并只保留存在的插件窗口几何记录', () => {
    const bounds = { x: 10, y: 20, width: 640, height: 480 };
    useAppWindows.getState().saveBounds('demo', bounds);
    useAppWindows.getState().saveBounds('acme', bounds);
    expect(useAppWindows.getState().bounds).toEqual({ demo: bounds, acme: bounds });
    useAppWindows.getState().removeBounds('demo');
    expect(useAppWindows.getState().bounds).toEqual({ acme: bounds });
    useAppWindows.getState().retainBounds(new Set(['acme']));
    expect(useAppWindows.getState().bounds).toEqual({ acme: bounds });
    useAppWindows.getState().retainBounds(new Set(['demo']));
    expect(useAppWindows.getState().bounds).toEqual({});
  });
});

describe('窗口与插件状态同步', () => {
  beforeEach(() => {
    useAppWindows.setState({ bounds: {} });
    useAppWindows.getState().closeAll();
  });

  it('插件禁用时关闭已打开窗口但保留几何记录', () => {
    useAppWindows.getState().openApp(DEMO);
    useAppWindows.getState().saveBounds('demo', { x: 10, y: 20, width: 640, height: 480 });
    syncAppWindowsWithPlugins([{ pluginId: 'demo', state: 'disabled' }]);
    expect(useAppWindows.getState().windows).toEqual([]);
    expect(useAppWindows.getState().activePluginId).toBeNull();
    expect(useAppWindows.getState().bounds.demo).toBeDefined();
  });

  it('插件卸载时关闭窗口并删除几何记录', () => {
    useAppWindows.getState().openApp(DEMO);
    useAppWindows.getState().saveBounds('demo', { x: 10, y: 20, width: 640, height: 480 });
    syncAppWindowsWithPlugins([]);
    expect(useAppWindows.getState().windows).toEqual([]);
    expect(useAppWindows.getState().bounds).toEqual({});
  });

  it('插件仍在运行或重新启用时保留窗口与记录', () => {
    useAppWindows.getState().openApp(DEMO);
    useAppWindows.getState().saveBounds('demo', { x: 10, y: 20, width: 640, height: 480 });
    syncAppWindowsWithPlugins([{ pluginId: 'demo', state: 'enabled' }]);
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);
    expect(useAppWindows.getState().bounds.demo).toBeDefined();
  });

  it('插件同步不会关闭内置窗口或清理其几何记录', () => {
    useAppWindows.getState().openApp(createRuntimeMonitorApp('资源'));
    useAppWindows.getState().openApp(createObserveLogsApp('日志'));
    useAppWindows.getState().saveBounds(RUNTIME_MONITOR_WINDOW_ID, { x: 10, y: 20, width: 640, height: 480 });
    useAppWindows.getState().saveBounds(OBSERVE_LOGS_WINDOW_ID, { x: 30, y: 40, width: 720, height: 520 });
    syncAppWindowsWithPlugins([]);
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual([
      RUNTIME_MONITOR_WINDOW_ID,
      OBSERVE_LOGS_WINDOW_ID,
    ]);
    expect(useAppWindows.getState().bounds[RUNTIME_MONITOR_WINDOW_ID]).toBeDefined();
    expect(useAppWindows.getState().bounds[OBSERVE_LOGS_WINDOW_ID]).toBeDefined();
  });
});

describe('应用打开分流', () => {
  beforeEach(() => {
    useAppWindows.getState().closeAll();
    usePreferences.setState({ windowMode: false });
  });

  it('视窗模式开启时走多窗口，不执行默认跳转', () => {
    usePreferences.setState({ windowMode: true });
    const fallback = vi.fn();
    openApp(DEMO, fallback);
    expect(fallback).not.toHaveBeenCalled();
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);
  });

  it('视窗模式关闭时执行默认跳转', () => {
    const fallback = vi.fn();
    openApp(DEMO, fallback);
    expect(fallback).toHaveBeenCalledTimes(1);
    expect(useAppWindows.getState().windows).toEqual([]);
  });

  it('无有效地址时回退默认跳转', () => {
    usePreferences.setState({ windowMode: true });
    const fallback = vi.fn();
    openApp(undefined, fallback);
    expect(fallback).toHaveBeenCalledTimes(1);
  });
});
