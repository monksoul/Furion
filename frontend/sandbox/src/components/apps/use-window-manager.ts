'use client';

import { useCallback, useEffect, useRef, useState, type RefObject } from 'react';
import { WindowManager, type WindowLabels } from '@/vendor/deskpane';
import { APP_FRAME_REFRESH_EVENT } from '@/lib/apps';
import { PLUGIN_INSTALL_WINDOW_ID } from '@/lib/app-window';
import { useAppWindows } from '@/stores/app-windows';
import { readWindowBounds, readWindowId, type WindowEntry } from '@/components/apps/app-window-utils';

/** 窗口管理器运行时 */
export interface WindowManagerRuntime {
  /** 窗口容器 */
  containerRef: RefObject<HTMLDivElement | null>;
  /** 窗口管理器 */
  managerRef: RefObject<WindowManager | null>;
  /** 窗口条目 */
  entriesRef: RefObject<Map<string, WindowEntry>>;
  /** 正在加载的窗口标识 */
  loadingPluginIds: ReadonlySet<string>;
  /** 刷新窗口 */
  refreshWindow: (pluginId: string) => void;
  /** 释放全部桥 */
  disposeAllBridges: () => void;
  /** 设置窗口加载态 */
  setWindowLoading: (pluginId: string, loading: boolean) => void;
  /** 关闭安装窗口 */
  closePluginInstallWindow: () => void;
}

/** 窗口管理器选项 */
export interface WindowManagerOptions {
  /** 是否多窗模式 */
  windowMode: boolean;
  /** 关闭应用窗口 */
  closeApp: (pluginId: string) => void;
  /** 设置活动窗口 */
  setActivePluginId: (pluginId: string | null) => void;
  /** 窗口控制按钮的本地化文字 */
  labels?: Partial<WindowLabels>;
}

/** 管理 DeskPane 窗口管理器生命周期 */
export function useWindowManager({
  windowMode,
  closeApp,
  setActivePluginId,
  labels,
}: WindowManagerOptions): WindowManagerRuntime {
  const containerRef = useRef<HTMLDivElement | null>(null);
  const managerRef = useRef<WindowManager | null>(null);
  const entriesRef = useRef<Map<string, WindowEntry>>(new Map());
  const labelsRef = useRef(labels);
  labelsRef.current = labels;
  const [loadingPluginIds, setLoadingPluginIds] = useState<ReadonlySet<string>>(() => new Set());

  const setWindowLoading = useCallback((pluginId: string, loading: boolean): void => {
    setLoadingPluginIds((current) => {
      if (current.has(pluginId) === loading) return current;
      const next = new Set(current);
      if (loading) next.add(pluginId);
      else next.delete(pluginId);
      return next;
    });
  }, []);

  const closePluginInstallWindow = useCallback((): void => {
    const manager = managerRef.current;
    if (manager !== null && manager.getWindowIds().includes(PLUGIN_INSTALL_WINDOW_ID)) {
      manager.close(PLUGIN_INSTALL_WINDOW_ID);
      return;
    }
    useAppWindows.getState().closeApp(PLUGIN_INSTALL_WINDOW_ID);
  }, []);

  const disposeAllBridges = useCallback(() => {
    for (const entry of entriesRef.current.values()) {
      entry.bridge?.dispose();
      if (entry.iconObjectUrl !== null) URL.revokeObjectURL(entry.iconObjectUrl);
    }
    entriesRef.current.clear();
  }, []);

  const refreshWindow = useCallback((pluginId: string): void => {
    const entry = entriesRef.current.get(pluginId);
    if (entry === undefined || entry.iframe === null) return;
    if (entry.sameOrigin) {
      try {
        entry.iframe.contentWindow?.location.reload();
        return;
      } catch {
        void 0;
      }
    }
    entry.iframe.src = entry.url;
  }, []);

  useEffect(() => {
    const container = containerRef.current;
    if (container === null) return undefined;
    const manager = new WindowManager({
      container,
      isolated: true,
      injectStyles: false,
      labels: labelsRef.current,
    });
    managerRef.current = manager;

    const persistBounds = (state: unknown): void => {
      const id = readWindowId(state);
      const bounds = readWindowBounds(state);
      if (id === null || bounds === null) return;
      useAppWindows.getState().saveBounds(id, bounds);
    };
    const offDragEnd = manager.events.on('window:drag-end', persistBounds);
    const offResizeEnd = manager.events.on('window:resize-end', persistBounds);

    const offOpened = manager.events.on('window:opened', (state) => {
      const id = readWindowId(state);
      if (id === null) return;
      setActivePluginId(id);
      useAppWindows.getState().markRestored(id);
    });
    const offFocused = manager.events.on('window:focused', (state) => {
      const id = readWindowId(state);
      if (id === null) return;
      setActivePluginId(id);
      useAppWindows.getState().markRestored(id);
    });
    const offMinimized = manager.events.on('window:minimized', (state) => {
      const id = readWindowId(state);
      if (id === null) return;
      useAppWindows.getState().markMinimized(id);
      if (useAppWindows.getState().activePluginId === id) setActivePluginId(null);
    });
    const offRestored = manager.events.on('window:restored', (state) => {
      const id = readWindowId(state);
      if (id !== null) useAppWindows.getState().markRestored(id);
    });

    const offClosed = manager.events.on('window:closed', (state) => {
      const id = readWindowId(state);
      if (id === null) return;
      const entry = entriesRef.current.get(id);
      entry?.bridge?.dispose();
      if (entry?.iconObjectUrl != null) URL.revokeObjectURL(entry.iconObjectUrl);
      entriesRef.current.delete(id);
      setWindowLoading(id, false);
      closeApp(id);
    });

    const handleDocumentPointerDown = (event: PointerEvent): void => {
      const target = event.target;
      if (!(target instanceof Element)) return;
      const windowEl = target.closest<HTMLElement>('.dp-window');
      if (windowEl !== null) {
        const id = windowEl.dataset.dpId;
        if (id !== undefined) {
          manager.focus(id);
          setActivePluginId(id);
        }
        return;
      }
      if (target.closest('[data-app-frame-menu], [data-app-window-dock], [role="menu"]') !== null) return;
      setActivePluginId(null);
    };
    const handleDocumentFocusIn = (event: FocusEvent): void => {
      const target = event.target;
      if (!(target instanceof Element)) return;
      if (target.closest('.dp-window, [data-app-frame-menu], [data-app-window-dock], [role="menu"]') !== null) return;
      setActivePluginId(null);
    };
    document.addEventListener('pointerdown', handleDocumentPointerDown, true);
    document.addEventListener('focusin', handleDocumentFocusIn);

    const handleRefresh = (): void => {
      const id = useAppWindows.getState().activePluginId;
      if (id === null) return;
      refreshWindow(id);
    };
    window.addEventListener(APP_FRAME_REFRESH_EVENT, handleRefresh);

    return () => {
      window.removeEventListener(APP_FRAME_REFRESH_EVENT, handleRefresh);
      document.removeEventListener('focusin', handleDocumentFocusIn);
      document.removeEventListener('pointerdown', handleDocumentPointerDown, true);
      offFocused();
      offOpened();
      offMinimized();
      offRestored();
      offClosed();
      offDragEnd();
      offResizeEnd();
      disposeAllBridges();
      manager.destroy();
      managerRef.current = null;
      useAppWindows.getState().setActivePluginId(null);
    };
  }, [closeApp, disposeAllBridges, refreshWindow, setActivePluginId, setWindowLoading]);

  useEffect(() => {
    if (windowMode) return;
    managerRef.current?.destroy();
    disposeAllBridges();
    useAppWindows.getState().closeAll();
  }, [windowMode, disposeAllBridges]);

  return {
    containerRef,
    managerRef,
    entriesRef,
    loadingPluginIds,
    refreshWindow,
    disposeAllBridges,
    setWindowLoading,
    closePluginInstallWindow,
  };
}
