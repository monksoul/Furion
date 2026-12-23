'use client';

import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslations } from 'next-intl';
import { AppWindow } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Center } from '@astryxdesign/core/Center';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Layout, LayoutContent } from '@astryxdesign/core/Layout';
import { Link } from '@astryxdesign/core/Link';
import { Section } from '@astryxdesign/core/Section';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { isFrameDenied, APP_FRAME_REFRESH_EVENT } from '@/lib/apps';
import { openApp as openAppWindow, openPluginInstallWindow } from '@/lib/app-window';
import { useAppWindows } from '@/stores/app-windows';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl, setQueryValue, useQueryParams } from '@/lib/query';
import { useSession } from '@/stores/session';
import { usePreferences } from '@/stores/preferences';
import { usePluginApps } from '@/hooks/use-plugin-apps';
import { orderedApps, pinnedApps, useAppSettingsState } from '@/hooks/use-app-settings';
import { useAppContextBridge } from '@/hooks/use-app-context-bridge';
import type { AppSettings } from '@/lib/api/schemas';
import { CapabilityGate } from '@/components/common/CapabilityGate';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PageLayout } from '@/components/common/PageLayout';
import { AppsOverview } from '@/components/apps/AppsOverview';
import { AppsSettingsDialog } from '@/components/apps/AppsSettingsDialog';

/** 应用工作区属性 */
export interface AppsViewProps {
  /** 当前语言 */
  locale: string;
}

/** iframe 无边框属性 */
const IFRAME_BORDER = { frameBorder: 0 } as const;

/** 嵌入状态 */
type FrameState = 'checking' | 'allowed' | 'blocked' | 'failed';

/** 应用工作区 */
export function AppsView({ locale }: AppsViewProps) {
  const t = useTranslations('apps');
  const pluginsT = useTranslations('plugins');
  const common = useTranslations('common');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const theme = usePreferences((state) => state.theme);
  const windowMode = usePreferences((state) => state.windowMode);
  const canView = account?.capabilities.pluginsView === true;
  const { apps, isLoading, isError, error, retry } = usePluginApps(canView);
  const appSettings = useAppSettingsState(canView);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const [saveError, setSaveError] = useState<unknown>(null);
  const pinned = useMemo(() => pinnedApps(apps, appSettings.settings), [apps, appSettings.settings]);
  const ordered = useMemo(() => orderedApps(apps, appSettings.settings), [apps, appSettings.settings]);
  const params = useQueryParams();
  const appId = params.get('app');
  const selected = appId === null ? undefined : apps.find((app) => app.pluginId === appId);
  const appUrl = selected?.url ?? null;
  const canInstall = account?.capabilities.pluginsInstall === true;
  const canManageSettings = account?.capabilities.settingsManage === true;
  const [frameState, setFrameState] = useState<FrameState>('checking');
  const [frameStatus, setFrameStatus] = useState<number | null>(null);
  const [reloadKey, setReloadKey] = useState(0);
  const [loadedUrl, setLoadedUrl] = useState<string | null>(null);
  const iframeRef = useRef<HTMLIFrameElement | null>(null);
  const iframeLoaded = appUrl !== null && loadedUrl === appUrl;
  const showProgress = frameState === 'checking' || !iframeLoaded;
  useAppContextBridge({ iframeRef, appUrl, locale, theme });

  const clearSelection = (): void => setQueryValue('app', null, 'replace');
  const installHref = consoleHref(base, locale, 'plugins?view=install');
  const openInstall = (): void => {
    if (windowMode) {
      openPluginInstallWindow(pluginsT('installTitle'));
      return;
    }
    goToQueryUrl(installHref);
  };
  const openApp = (pluginId: string): void => {
    openAppWindow(
      apps.find((item) => item.pluginId === pluginId),
      () => setQueryValue('app', pluginId, 'push'),
    );
  };
  const openPluginDetail = (pluginId: string): void =>
    goToQueryUrl(consoleHref(base, locale, 'plugins?view=detail&id=' + encodeURIComponent(pluginId)));

  useEffect(() => {
    if (!windowMode || appId === null || selected === undefined) return;
    useAppWindows.getState().openApp(selected);
    setQueryValue('app', null, 'replace');
  }, [windowMode, appId, selected]);

  useEffect(() => {
    const handleRefresh = (): void => setReloadKey((value) => value + 1);
    window.addEventListener(APP_FRAME_REFRESH_EVENT, handleRefresh);
    return () => window.removeEventListener(APP_FRAME_REFRESH_EVENT, handleRefresh);
  }, []);

  useEffect(() => {
    if (appUrl === null) return;
    setFrameState('checking');
    setFrameStatus(null);
    setLoadedUrl(null);
    if (!appUrl.startsWith('/')) {
      setFrameState('allowed');
      return;
    }
    let cancelled = false;
    void fetch(appUrl, { credentials: 'same-origin', redirect: 'follow' })
      .then((response) => {
        if (cancelled) return;
        if (!response.ok) {
          setFrameStatus(response.status);
          setFrameState('failed');
          return;
        }
        setFrameState(isFrameDenied(response.headers) ? 'blocked' : 'allowed');
      })
      .catch(() => {
        if (!cancelled) setFrameState('failed');
      });
    return () => {
      cancelled = true;
    };
  }, [appUrl, reloadKey]);

  const unavailable = (
    <PageLayout title={t('title')} description={t('description')}>
      <Section variant="transparent" padding={4}>
        <EmptyState
          title={t('unavailableTitle')}
          description={t('unavailableDescription')}
          icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
          actions={<Button label={t('clearSelection')} variant="secondary" onClick={clearSelection} />}
          isCompact
        />
      </Section>
    </PageLayout>
  );

  const togglePin = (pluginId: string): void => {
    if (!canManageSettings) return;
    const current = appSettings.settings.pinnedPluginIds;
    const next = current.includes(pluginId) ? current.filter((id) => id !== pluginId) : [...current, pluginId];
    setSaveError(null);
    void appSettings.save({ ...appSettings.settings, pinnedPluginIds: next }).catch((failure: unknown) => {
      setSaveError(failure);
    });
  };

  const saveSettings = async (next: AppSettings): Promise<unknown> => {
    if (!canManageSettings) return appSettings.settings;
    setSaveError(null);
    try {
      return await appSettings.save(next);
    } catch (failure) {
      setSaveError(failure);
      throw failure;
    }
  };

  const overview = (
    <>
      <AppsOverview
        apps={ordered}
        pinned={pinned}
        aliases={appSettings.settings.aliases}
        canInstall={canInstall}
        canManageSettings={canManageSettings}
        onOpenApp={openApp}
        onViewDetails={openPluginDetail}
        onInstall={openInstall}
        onTogglePin={togglePin}
        onOpenSettings={() => {
          setSaveError(null);
          setSettingsOpen(true);
        }}
      />
      {canManageSettings ? (
        <AppsSettingsDialog
          isOpen={settingsOpen}
          onOpenChange={setSettingsOpen}
          apps={apps}
          settings={appSettings.settings}
          isSaving={appSettings.isSaving}
          error={saveError}
          onSave={saveSettings}
        />
      ) : null}
    </>
  );

  let frameContent;
  if (selected !== undefined && appUrl !== null && frameState === 'blocked') {
    frameContent = (
      <LayoutContent padding={4} isScrollable={false}>
        <EmptyState
          title={t('frameBlockedTitle')}
          description={t('frameBlockedDescription')}
          icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
          actions={
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Button label={t('clearSelection')} variant="secondary" onClick={clearSelection} />
              <Link href={appUrl} isExternalLink newTabLabel={common('openInNewTab')}>
                {common('openInNewTab')}
              </Link>
            </HStack>
          }
          isCompact
        />
      </LayoutContent>
    );
  } else if (selected !== undefined && appUrl !== null && frameState === 'failed') {
    frameContent = (
      <LayoutContent padding={4} isScrollable={false}>
        <EmptyState
          title={t('frameErrorTitle')}
          description={frameStatus !== null ? t('frameHttpError', { status: frameStatus }) : t('frameNetworkError')}
          icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
          actions={
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Button label={common('retry')} variant="primary" onClick={() => setReloadKey((value) => value + 1)} />
              <Button label={t('clearSelection')} variant="secondary" onClick={clearSelection} />
            </HStack>
          }
          isCompact
        />
      </LayoutContent>
    );
  } else {
    frameContent = (
      <LayoutContent padding={0} isScrollable={false} label={selected?.name}>
        <VStack width="100%" height="100%">
          {showProgress ? (
            <Center width="100%" height="100%">
              <VStack gap={3} hAlign="center" align="center">
                <Spinner size="lg" label={common('loading')} />
                <Text type="supporting" color="secondary">
                  {selected?.name}
                </Text>
              </VStack>
            </Center>
          ) : null}
          <iframe
            ref={iframeRef}
            key={selected?.pluginId + ':' + reloadKey}
            hidden={showProgress}
            loading="eager"
            src={appUrl ?? undefined}
            title={selected?.name}
            width="100%"
            height="100%"
            onLoad={() => {
              if (appUrl !== null) setLoadedUrl(appUrl);
            }}
            {...IFRAME_BORDER}
          />
        </VStack>
      </LayoutContent>
    );
  }

  let content;
  if (isLoading) {
    content = (
      <PageLayout title={t('title')} description={t('description')}>
        <Section variant="transparent" padding={4}>
          <LoadingSection rows={4} compact />
        </Section>
      </PageLayout>
    );
  } else if (isError) {
    content = (
      <PageLayout title={t('title')} description={t('description')}>
        <Section variant="transparent" padding={4}>
          <ErrorState error={error} onRetry={retry} compact />
        </Section>
      </PageLayout>
    );
  } else if (appId !== null) {
    content = selected === undefined || appUrl === null ? unavailable : <Layout height="fill" content={frameContent} />;
  } else {
    content = overview;
  }

  return (
    <CapabilityGate capability="pluginsView" locale={locale}>
      {content}
    </CapabilityGate>
  );
}
