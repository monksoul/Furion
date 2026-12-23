'use client';

import { Fragment, useCallback, useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { useTranslations } from 'next-intl';
import { Center } from '@astryxdesign/core/Center';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { WindowManager } from '@/vendor/deskpane';
import { createHostBridge, type FurionAuthContext, type FurionHostBridge } from '@furion/plugin-sdk';
import { useSession } from '@/stores/session';
import { usePreferences } from '@/stores/preferences';
import { useAppWindows, type AppWindowBounds, type AppWindowOpenRequest } from '@/stores/app-windows';
import { getAccessToken, getAccessTokenExpiresAt, renewAccessToken } from '@/lib/auth/session';
import { APP_FRAME_REFRESH_EVENT } from '@/lib/apps';
import { OBSERVE_LOGS_WINDOW_ID, PLUGIN_INSTALL_WINDOW_ID, isBuiltinWindowId } from '@/lib/app-window';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { useAppSettings, usePlugins } from '@/lib/api/hooks';
import { EMPTY_APP_SETTINGS, menuLabel, orderedApps } from '@/hooks/use-app-settings';
import { usePluginApps } from '@/hooks/use-plugin-apps';
import { useSelectedWorkspace } from '@/hooks/use-workspace';
import { apiRequestBlob } from '@/lib/api/client';
import { syncAppWindowsWithPlugins } from '@/lib/window-sync';
import type { Account } from '@/lib/api/schemas';
import { AppWindowDock } from '@/components/apps/AppWindowDock';
import { AppLauncherButton } from '@/components/apps/AppLauncherButton';
import { AppActionsMenu } from '@/components/apps/AppActionsMenu';
import { PageRefreshContext } from '@/components/common/PageRefreshContext';
import { HostMonitorView } from '@/components/runtime/HostMonitorView';
import { LogsView } from '@/components/observe/LogsView';
import { PackageUploadView } from '@/components/plugins/PackageUploadView';

const ignorePageRefresh = (): void => {};

/** 应用多窗口宿主属性 */
export interface AppWindowHostProps {
  /** 当前语言 */
  locale: string;
}

/** 单个窗口的 iframe 与上下文桥 */
interface WindowEntry {
  iframe: HTMLIFrameElement | null;
  url: string;
  sameOrigin: boolean;
  bridge: FurionHostBridge | null;
  /** 标题栏图标对象地址，关闭窗口时释放 */
  iconObjectUrl: string | null;
  /** 标题栏自定动作插槽，供 React 菜单 portal 挂载 */
  headerActions: HTMLElement | null;
  /** 加载遮罩容器，供 React 加载态 portal 挂载 */
  loadingOverlay: HTMLElement | null;
  /** 内置 React 内容容器 */
  contentHost: HTMLElement | null;
}

/** 窗口加载态，与非窗口模式一致 */
function WindowLoading({ name }: { name: string }) {
  const common = useTranslations('common');
  return (
    <Center width="100%" height="100%">
      <VStack gap={3} hAlign="center" align="center">
        <Spinner size="lg" label={common('loading')} />
        <Text type="supporting" color="secondary">
          {name}
        </Text>
      </VStack>
    </Center>
  );
}

/** 由会话构造插件认证上下文 */
function toAuthContext(account: Account | null): FurionAuthContext | null {
  const token = getAccessToken();
  if (token === null || account === null) return null;
  return {
    accessToken: token,
    expiresAt: new Date(getAccessTokenExpiresAt()).toISOString(),
    user: {
      username: account.user.username ?? '',
      displayName: account.user.displayName ?? account.user.username ?? '',
      roles: [...account.user.roles],
    },
  };
}

/** 判断应用地址是否同源 */
function isSameOrigin(url: string): boolean {
  try {
    return new URL(url, window.location.origin).origin === window.location.origin;
  } catch {
    return false;
  }
}

/** 从事件负载中读取窗口标识 */
function readWindowId(state: unknown): string | null {
  const id = (state as { id?: unknown } | null)?.id;
  return typeof id === 'string' ? id : null;
}

/** 从事件负载中读取窗口几何信息 */
function readWindowBounds(state: unknown): AppWindowBounds | null {
  const value = state as { x?: unknown; y?: unknown; width?: unknown; height?: unknown } | null;
  if (value === null || value === undefined) return null;
  const { x, y, width, height } = value;
  if (
    typeof x !== 'number' ||
    typeof y !== 'number' ||
    typeof width !== 'number' ||
    typeof height !== 'number' ||
    !Number.isFinite(x) ||
    !Number.isFinite(y) ||
    !Number.isFinite(width) ||
    !Number.isFinite(height)
  ) {
    return null;
  }
  return { x, y, width, height };
}

/** 应用多窗口宿主 */
export function AppWindowHost({ locale }: AppWindowHostProps) {
  const containerRef = useRef<HTMLDivElement | null>(null);
  const managerRef = useRef<WindowManager | null>(null);
  const entriesRef = useRef<Map<string, WindowEntry>>(new Map());
  const processedRequestRef = useRef<AppWindowOpenRequest | null>(null);
  const previousWindowIdsRef = useRef<ReadonlySet<string>>(new Set());
  const openRequest = useAppWindows((state) => state.openRequest);
  const windows = useAppWindows((state) => state.windows);
  const activePluginId = useAppWindows((state) => state.activePluginId);
  const minimizedPluginIds = useAppWindows((state) => state.minimizedPluginIds);
  const closeApp = useAppWindows((state) => state.closeApp);
  const setActivePluginId = useAppWindows((state) => state.setActivePluginId);
  const windowMode = usePreferences((state) => state.windowMode);
  const theme = usePreferences((state) => state.theme);
  const base = useAdminBase(locale);
  const plugins = usePlugins(windowMode);
  const appSettings = useAppSettings(windowMode);
  const aliases = appSettings.data?.aliases ?? EMPTY_APP_SETTINGS.aliases;
  const aliasesRef = useRef(aliases);
  aliasesRef.current = aliases;
  const selected = useSelectedWorkspace(locale);
  const canApps = useSession((state) => state.account?.capabilities.pluginsView === true);
  const launcherEnabled = windowMode && selected !== 'apps' && canApps;
  const { apps: launcherApps } = usePluginApps(launcherEnabled);
  const launcherItems = orderedApps(launcherApps, appSettings.data ?? EMPTY_APP_SETTINGS);
  const [loadingPluginIds, setLoadingPluginIds] = useState<ReadonlySet<string>>(() => new Set());
  const [, setPortalVersion] = useState(0);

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

  const sessionRef = useRef({ status: useSession.getState().status, account: useSession.getState().account });
  useEffect(
    () =>
      useSession.subscribe((state) => {
        sessionRef.current = { status: state.status, account: state.account };
      }),
    [],
  );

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
    const manager = new WindowManager({ container, isolated: true, injectStyles: false });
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
      iframe.style.border = '0';
      iframe.style.visibility = 'hidden';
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
            return { auth, locale, theme };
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
        iframe.style.visibility = 'visible';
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
  }, [windows, openRequest, windowMode, locale, theme, setWindowLoading]);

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
  }, [openRequest, windowMode]);

  useEffect(() => {
    const manager = managerRef.current;
    if (manager === null) return;
    for (const app of useAppWindows.getState().windows) {
      const displayName = menuLabel(app, aliases);
      manager.setTitle(app.pluginId, displayName);
      const entry = entriesRef.current.get(app.pluginId);
      if (entry !== undefined && entry.iframe !== null) entry.iframe.title = displayName;
    }
  }, [aliases]);

  useEffect(() => {
    if (!windowMode) return;
    const items = plugins.data?.items;
    if (items === undefined) return;
    syncAppWindowsWithPlugins(items);
  }, [windowMode, plugins.data]);

  useEffect(() => {
    for (const entry of entriesRef.current.values()) entry.bridge?.publish();
  }, [theme, locale]);

  useEffect(() => {
    const manager = managerRef.current;
    if (manager === null) return;
    const active = new Set(windows.map((item) => item.pluginId));
    for (const id of manager.getWindowIds()) {
      if (!active.has(id)) manager.close(id);
    }
  }, [windows]);

  const handleDockSelect = (pluginId: string): void => {
    const manager = managerRef.current;
    if (manager === null) return;
    const win = manager.getState(pluginId);
    if (win === undefined) return;
    if (win.isMinimized) {
      manager.restore(pluginId);
      manager.focus(pluginId);
      setActivePluginId(pluginId);
      return;
    }
    if (win.isActive) {
      if (activePluginId === pluginId) {
        manager.minimize(pluginId);
      } else {
        setActivePluginId(pluginId);
      }
      return;
    }
    manager.focus(pluginId);
    setActivePluginId(pluginId);
  };

  const handleDockViewDetails = (pluginId: string): void => {
    goToQueryUrl(consoleHref(base, locale, 'plugins?view=detail&id=' + encodeURIComponent(pluginId)));
  };
  const handleDockClose = (pluginId: string): void => {
    managerRef.current?.close(pluginId);
  };
  const handleDockCloseOthers = (pluginId: string): void => {
    const manager = managerRef.current;
    if (manager === null) return;
    for (const id of manager.getWindowIds()) {
      if (id !== pluginId) manager.close(id);
    }
    const win = manager.getState(pluginId);
    if (win !== undefined) {
      if (win.isMinimized) manager.restore(pluginId);
      manager.focus(pluginId);
      setActivePluginId(pluginId);
    }
  };
  const handleDockCloseAll = (): void => {
    const manager = managerRef.current;
    if (manager === null) return;
    for (const id of manager.getWindowIds()) manager.close(id);
  };
  const handleDockMinimizeAll = (): void => {
    const manager = managerRef.current;
    if (manager === null) return;
    for (const id of manager.getWindowIds()) {
      const win = manager.getState(id);
      if (win !== undefined && !win.isMinimized) manager.minimize(id);
    }
  };
  const handleDockOpenAll = (): void => {
    const manager = managerRef.current;
    if (manager !== null) {
      let lastRestored: string | null = null;
      for (const id of manager.getWindowIds()) {
        const win = manager.getState(id);
        if (win !== undefined && win.isMinimized) {
          manager.restore(id);
          lastRestored = id;
        }
      }
      if (lastRestored !== null) manager.focus(lastRestored);
    }
    for (const app of launcherItems) useAppWindows.getState().openApp(app);
  };
  const launcher =
    launcherEnabled && launcherItems.length > 0 ? (
      <AppLauncherButton
        apps={launcherItems}
        aliases={aliases}
        onMinimizeAll={handleDockMinimizeAll}
        onCloseAll={handleDockCloseAll}
        onOpenAll={handleDockOpenAll}
      />
    ) : null;

  return (
    <>
      <div ref={containerRef} data-app-windows-host="" />
      {windows.map((app) => {
        const entry = entriesRef.current.get(app.pluginId);
        if (entry === undefined) return null;
        const displayName = menuLabel(app, aliases);
        const builtin = isBuiltinWindowId(app.pluginId);
        return (
          <Fragment key={app.pluginId}>
            {builtin && entry.contentHost !== null
              ? createPortal(
                  <PageRefreshContext.Provider value={ignorePageRefresh}>
                    {app.pluginId === PLUGIN_INSTALL_WINDOW_ID ? (
                      <PackageUploadView
                        locale={locale}
                        kind="install"
                        targetId={null}
                        onClose={closePluginInstallWindow}
                      />
                    ) : app.pluginId === OBSERVE_LOGS_WINDOW_ID ? (
                      <LogsView locale={locale} />
                    ) : (
                      <HostMonitorView locale={locale} />
                    )}
                  </PageRefreshContext.Provider>,
                  entry.contentHost,
                )
              : null}
            {!builtin && entry.headerActions !== null
              ? createPortal(
                  <AppActionsMenu
                    locale={locale}
                    pluginId={app.pluginId}
                    displayName={displayName}
                    appUrl={app.url}
                    onRefresh={() => refreshWindow(app.pluginId)}
                  />,
                  entry.headerActions,
                )
              : null}
            {!builtin && entry.loadingOverlay !== null && loadingPluginIds.has(app.pluginId)
              ? createPortal(<WindowLoading name={displayName} />, entry.loadingOverlay)
              : null}
          </Fragment>
        );
      })}
      {windowMode && (windows.length > 0 || launcher !== null) ? (
        <AppWindowDock
          windows={windows}
          aliases={aliases}
          activePluginId={activePluginId}
          minimizedPluginIds={minimizedPluginIds}
          launcher={launcher}
          onSelect={handleDockSelect}
          onViewDetails={handleDockViewDetails}
          onRefresh={refreshWindow}
          onClose={handleDockClose}
          onCloseOthers={handleDockCloseOthers}
          onCloseAll={handleDockCloseAll}
          onMinimizeAll={handleDockMinimizeAll}
        />
      ) : null}
    </>
  );
}
