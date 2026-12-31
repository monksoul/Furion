'use client';

import { useEffect, useRef, useState, type RefObject } from 'react';
import { createHostBridge, type FurionHostBridge, type FurionThemeMode } from '@furion/plugin-sdk';
import type { WindowManager } from '@/vendor/deskpane';
import { useSession } from '@/stores/session';
import { useAppWindows, type AppWindowOpenRequest } from '@/stores/app-windows';
import { renewAccessToken } from '@/lib/auth/session';
import { apiRequestBlob } from '@/lib/api/client';
import { isBuiltinWindowId } from '@/lib/app-window';
import type { PluginApp } from '@/lib/apps';
import { menuLabel } from '@/hooks/use-app-settings';
import { isSameOrigin, toAuthContext, type WindowEntry } from '@/components/apps/app-window-utils';

/** 窗口条目同步选项 */
export interface WindowEntriesOptions {
  /** 窗口管理器引用 */
  managerRef: RefObject<WindowManager | null>;
  /** 窗口条目引用 */
  entriesRef: RefObject<Map<string, WindowEntry>>;
  /** 设置窗口加载态 */
  setWindowLoading: (pluginId: string, loading: boolean) => void;
  /** 当前打开的应用窗口 */
  windows: PluginApp[];
  /** 最近的打开请求 */
  openRequest: AppWindowOpenRequest | null;
  /** 是否多窗模式 */
  windowMode: boolean;
  /** 当前语言 */
  locale: string;
  /** 当前主题 */
  theme: FurionThemeMode;
  /** 应用别名 */
  aliases: Readonly<Record<string, string>>;
}

/** 同步应用窗口条目与上下文桥 */
export function useWindowEntries({
  managerRef,
  entriesRef,
  setWindowLoading,
  windows,
  openRequest,
  windowMode,
  locale,
  theme,
  aliases,
}: WindowEntriesOptions): void {
  const processedRequestRef = useRef<AppWindowOpenRequest | null>(null);
  const previousWindowIdsRef = useRef<ReadonlySet<string>>(new Set());
  const aliasesRef = useRef(aliases);
  aliasesRef.current = aliases;
  const hostContextRef = useRef({ locale, theme });
  hostContextRef.current = { locale, theme };
  const [, setPortalVersion] = useState(0);
  const sessionRef = useRef({ status: useSession.getState().status, account: useSession.getState().account });

  useEffect(
    () =>
      useSession.subscribe((state) => {
        sessionRef.current = { status: state.status, account: state.account };
      }),
    [],
  );

  useEffect(() => {
    if (!windowMode) {
      previousWindowIdsRef.current = new Set();
      return;
    }
    const manager = managerRef.current;
    if (manager === null) return;
    const previousIds = previousWindowIdsRef.current;
    previousWindowIdsRef.current = new Set(windows.map((app) => app.pluginId));
    const managerIds = new Set(manager.getWindowIds());
    const request = processedRequestRef.current === openRequest ? null : openRequest;
    const pending = windows.filter(
      (app) =>
        !managerIds.has(app.pluginId) && (!previousIds.has(app.pluginId) || request?.app.pluginId === app.pluginId),
    );
    if (pending.length === 0) return;

    for (const app of pending) {
      const previous = entriesRef.current.get(app.pluginId);
      if (previous !== undefined) {
        previous.bridge?.dispose();
        if (previous.iconObjectUrl !== null) URL.revokeObjectURL(previous.iconObjectUrl);
        entriesRef.current.delete(app.pluginId);
      }
      const displayName = menuLabel(app, aliasesRef.current);
      const saved = useAppWindows.getState().bounds[app.pluginId];
      const offset = manager.getWindowIds().length * 28;
      const geometry =
        saved === undefined
          ? { x: 120 + (offset % 280), y: 80 + (offset % 240), width: 900, height: 620 }
          : {
              x: saved.x,
              y: saved.y,
              width: Math.min(saved.width, Math.max(200, window.innerWidth)),
              height: Math.min(saved.height, Math.max(120, window.innerHeight)),
            };

      if (isBuiltinWindowId(app.pluginId)) {
        const contentHost = document.createElement('div');
        contentHost.classList.add('dp-window-builtin-content');
        const entry: WindowEntry = {
          iframe: null,
          url: '',
          sameOrigin: false,
          bridge: null,
          iconObjectUrl: null,
          headerActions: null,
          loadingOverlay: null,
          contentHost,
        };
        entriesRef.current.set(app.pluginId, entry);
        manager.open({ id: app.pluginId, title: displayName, content: contentHost, ...geometry });
        setPortalVersion((value) => value + 1);
        continue;
      }

      const iframe = document.createElement('iframe');
      iframe.src = app.url;
      iframe.title = displayName;
      iframe.width = '100%';
      iframe.height = '100%';
      iframe.classList.add('dp-window-iframe-loading');
      iframe.loading = 'eager';

      const content = document.createElement('div');
      content.classList.add('dp-window-content');
      const loadingOverlay = document.createElement('div');
      loadingOverlay.classList.add('dp-window-loading');
      content.append(iframe, loadingOverlay);

      const sameOrigin = isSameOrigin(app.url);

      let bridge: FurionHostBridge | null = null;
      if (sameOrigin) {
        bridge = createHostBridge({
          targetWindow: () => iframe.contentWindow,
          getContext: () => {
            const current = sessionRef.current;
            if (current.status !== 'authenticated') return null;
            const auth = toAuthContext(current.account);
            if (auth === null) return null;
            return { auth, locale: hostContextRef.current.locale, theme: hostContextRef.current.theme };
          },
          refreshAuth: async () => {
            const outcome = await renewAccessToken(true);
            if (outcome !== 'renewed') return null;
            return toAuthContext(sessionRef.current.account);
          },
        });
        bridge.publish();
      }

      const entry: WindowEntry = {
        iframe,
        url: app.url,
        sameOrigin,
        bridge,
        iconObjectUrl: null,
        headerActions: null,
        loadingOverlay,
        contentHost: null,
      };
      const handleLoad = (): void => {
        if (entriesRef.current.get(app.pluginId) !== entry) return;
        iframe.classList.remove('dp-window-iframe-loading');
        setWindowLoading(app.pluginId, false);
      };
      iframe.addEventListener('load', handleLoad);
      entriesRef.current.set(app.pluginId, entry);
      manager.open({ id: app.pluginId, title: displayName, content, ...geometry });
      entry.headerActions = manager.getHeaderActionsElement(app.pluginId) ?? null;
      setWindowLoading(app.pluginId, true);
      if (app.iconUrl !== null) {
        const iconUrl = app.iconUrl;
        void apiRequestBlob(iconUrl, { absolute: true, headers: { Accept: 'image/*' } })
          .then((blob) => {
            if (entriesRef.current.get(app.pluginId) !== entry) return;
            const objectUrl = URL.createObjectURL(blob);
            entry.iconObjectUrl = objectUrl;
            manager.setIcon(app.pluginId, objectUrl);
          })
          .catch(() => undefined);
      }
    }
  }, [windows, openRequest, windowMode, setWindowLoading, managerRef, entriesRef]);

  useEffect(() => {
    if (!windowMode) return;
    const request: AppWindowOpenRequest | null = openRequest;
    if (request === null) {
      processedRequestRef.current = null;
      return;
    }
    const manager = managerRef.current;
    if (manager === null || processedRequestRef.current === request) return;
    processedRequestRef.current = request;
    if (manager.getWindowIds().includes(request.app.pluginId)) {
      manager.focus(request.app.pluginId);
    }
  }, [openRequest, windowMode, managerRef]);

  useEffect(() => {
    const manager = managerRef.current;
    if (manager === null) return;
    for (const app of useAppWindows.getState().windows) {
      const displayName = menuLabel(app, aliases);
      manager.setTitle(app.pluginId, displayName);
      const entry = entriesRef.current.get(app.pluginId);
      if (entry !== undefined && entry.iframe !== null) entry.iframe.title = displayName;
    }
  }, [aliases, managerRef, entriesRef]);

  useEffect(() => {
    for (const entry of entriesRef.current.values()) entry.bridge?.publish();
  }, [theme, locale, entriesRef]);

  useEffect(() => {
    const manager = managerRef.current;
    if (manager === null) return;
    const active = new Set(windows.map((item) => item.pluginId));
    for (const id of manager.getWindowIds()) {
      if (!active.has(id)) manager.close(id);
    }
  }, [windows, managerRef]);
}
