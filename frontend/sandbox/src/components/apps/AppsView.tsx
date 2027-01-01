'use client';

import { useEffect, useMemo, useState } from 'react';
import { useTranslations } from 'next-intl';
import { AppWindow } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { Layout } from '@astryxdesign/core/Layout';
import { Section } from '@astryxdesign/core/Section';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { openApp as openAppWindow, openPluginInstallWindow } from '@/lib/app-window';
import { useAppWindows } from '@/stores/app-windows';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl, setQueryValue, useQueryParams } from '@/lib/query';
import { useSession } from '@/stores/session';
import { usePreferences } from '@/stores/preferences';
import { usePluginApps } from '@/hooks/use-plugin-apps';
import { orderedApps, pinnedApps, useAppSettingsState } from '@/hooks/use-app-settings';
import { MAX_APP_SETTINGS_PINNED } from '@/lib/apps-settings-validation';
import type { AppSettings } from '@/lib/api/schemas';
import { CapabilityGate } from '@/components/common/CapabilityGate';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PageLayout } from '@/components/common/PageLayout';
import { AppFramePanel } from '@/components/apps/AppFramePanel';
import { AppsOverview } from '@/components/apps/AppsOverview';
import { AppsSettingsDialog } from '@/components/apps/AppsSettingsDialog';

/** 应用工作区属性 */
export interface AppsViewProps {
  /** 当前语言 */
  locale: string;
}

/** 应用工作区 */
export function AppsView({ locale }: AppsViewProps) {
  const t = useTranslations('apps');
  const pluginsT = useTranslations('plugins');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const theme = usePreferences((state) => state.theme);
  const windowMode = usePreferences((state) => state.windowMode);
  const canView = account?.capabilities.pluginsView === true;
  const { apps, isLoading, isError, error, retry } = usePluginApps(canView);
  const appSettings = useAppSettingsState(canView);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const [saveError, setSaveError] = useState<unknown>(null);
  const [pinError, setPinError] = useState<'limit' | { failure: unknown } | null>(null);
  const pinned = useMemo(() => pinnedApps(apps, appSettings.settings), [apps, appSettings.settings]);
  const ordered = useMemo(() => orderedApps(apps, appSettings.settings), [apps, appSettings.settings]);
  const params = useQueryParams();
  const appId = params.get('app');
  const selected = appId === null ? undefined : apps.find((app) => app.pluginId === appId);
  const canInstall = account?.capabilities.pluginsInstall === true;
  const canManageSettings = account?.capabilities.settingsManage === true;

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
    if (!canManageSettings || !appSettings.hasData) return;
    const current = appSettings.settings.pinnedPluginIds;
    const removing = current.includes(pluginId);
    if (!removing && new Set(current).size >= MAX_APP_SETTINGS_PINNED) {
      setPinError('limit');
      return;
    }
    const next = removing ? current.filter((id) => id !== pluginId) : [...current, pluginId];
    setPinError(null);
    void appSettings.save({ ...appSettings.settings, pinnedPluginIds: next }).catch((failure: unknown) => {
      setPinError({ failure });
    });
  };

  const saveSettings = async (next: AppSettings): Promise<unknown> => {
    if (!canManageSettings || !appSettings.hasData) return appSettings.settings;
    setSaveError(null);
    try {
      return await appSettings.save(next);
    } catch (failure) {
      setSaveError(failure);
      throw failure;
    }
  };

  const settingsLoadFailed = canView && !appSettings.hasData && appSettings.error !== undefined;
  const pinNotice =
    pinError === null && !settingsLoadFailed ? undefined : (
      <VStack gap={2} width="100%">
        {pinError === null ? null : pinError === 'limit' ? (
          <Banner
            role="alert"
            status="error"
            title={t('pinLimitTitle')}
            description={t('pinLimitDescription', { limit: MAX_APP_SETTINGS_PINNED })}
            collapsible={false}
          />
        ) : (
          <ErrorState error={pinError.failure} compact />
        )}
        {settingsLoadFailed ? (
          <ErrorState
            error={appSettings.error}
            onRetry={appSettings.reload}
            isRetrying={appSettings.isValidating}
            compact
          />
        ) : null}
      </VStack>
    );

  const settingsReady = canManageSettings && appSettings.hasData;

  const overview = (
    <>
      <AppsOverview
        apps={ordered}
        pinned={pinned}
        aliases={appSettings.settings.aliases}
        canInstall={canInstall}
        canManageSettings={settingsReady}
        onOpenApp={openApp}
        onViewDetails={openPluginDetail}
        onInstall={openInstall}
        onTogglePin={togglePin}
        onOpenSettings={() => {
          setSaveError(null);
          setPinError(null);
          setSettingsOpen(true);
        }}
        notice={pinNotice}
      />
      {settingsReady ? (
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
    content =
      selected === undefined ? (
        unavailable
      ) : (
        <Layout
          height="fill"
          content={<AppFramePanel app={selected} locale={locale} theme={theme} onClearSelection={clearSelection} />}
        />
      );
  } else {
    content = overview;
  }

  return (
    <CapabilityGate capability="pluginsView" locale={locale}>
      {content}
    </CapabilityGate>
  );
}
