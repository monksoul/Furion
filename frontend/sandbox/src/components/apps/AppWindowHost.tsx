'use client';

import { Fragment, useEffect, useMemo } from 'react';
import { createPortal } from 'react-dom';
import { useTranslations } from 'next-intl';
import { Center } from '@astryxdesign/core/Center';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useSession } from '@/stores/session';
import { usePreferences } from '@/stores/preferences';
import { useAppWindows } from '@/stores/app-windows';
import { OBSERVE_LOGS_WINDOW_ID, PLUGIN_INSTALL_WINDOW_ID, isBuiltinWindowId } from '@/lib/app-window';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { useAppSettings, usePlugins } from '@/lib/api/hooks';
import { EMPTY_APP_SETTINGS, menuLabel, orderedApps } from '@/hooks/use-app-settings';
import { usePluginApps } from '@/hooks/use-plugin-apps';
import { syncAppWindowsWithPlugins } from '@/lib/window-sync';
import { useWindowManager } from '@/components/apps/use-window-manager';
import { useWindowEntries } from '@/components/apps/use-window-entries';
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

/** 应用多窗口宿主 */
export function AppWindowHost({ locale }: AppWindowHostProps) {
  const appsT = useTranslations('apps');
  const windowLabels = useMemo(
    () => ({
      minimize: appsT('windowMinimize'),
      maximize: appsT('windowMaximize'),
      restore: appsT('windowRestore'),
      close: appsT('windowClose'),
      notResizable: appsT('windowNotResizable'),
    }),
    [appsT],
  );
  const openRequest = useAppWindows((state) => state.openRequest);
  const windows = useAppWindows((state) => state.windows);
  const activePluginId = useAppWindows((state) => state.activePluginId);
  const minimizedPluginIds = useAppWindows((state) => state.minimizedPluginIds);
  const closeApp = useAppWindows((state) => state.closeApp);
  const setActivePluginId = useAppWindows((state) => state.setActivePluginId);
  const windowMode = usePreferences((state) => state.windowMode);
  const theme = usePreferences((state) => state.theme);
  const base = useAdminBase(locale);
  const canApps = useSession((state) => state.account?.capabilities.pluginsView === true);
  const plugins = usePlugins(windowMode && canApps);
  const appSettings = useAppSettings(windowMode && canApps);
  const aliases = appSettings.data?.aliases ?? EMPTY_APP_SETTINGS.aliases;
  const launcherEnabled = windowMode && canApps;
  const { apps: launcherApps } = usePluginApps(launcherEnabled);
  const launcherItems = orderedApps(launcherApps, appSettings.data ?? EMPTY_APP_SETTINGS);
  const {
    containerRef,
    managerRef,
    entriesRef,
    loadingPluginIds,
    refreshWindow,
    setWindowLoading,
    closePluginInstallWindow,
  } = useWindowManager({ windowMode, closeApp, setActivePluginId, labels: windowLabels });
  useWindowEntries({
    managerRef,
    entriesRef,
    setWindowLoading,
    windows,
    openRequest,
    windowMode,
    locale,
    theme,
    aliases,
  });

  useEffect(() => {
    if (!windowMode) return;
    const items = plugins.data?.items;
    if (items === undefined) return;
    syncAppWindowsWithPlugins(items);
  }, [windowMode, plugins.data]);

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
