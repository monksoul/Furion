'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { AppWindow, Plus, ShieldX } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { useFrontendScripts } from '@/lib/api/hooks';
import { openRuntimeMonitorWindow } from '@/lib/app-window';
import { MAX_FRONTEND_SCRIPTS } from '@/lib/constants';
import { useAdminBase } from '@/lib/location';
import { readQueryView } from '@/lib/query-view';
import { useQueryParams } from '@/lib/query';
import { SANDBOX_PERMISSIONS } from '@/lib/authz';
import { useSession } from '@/stores/session';
import { usePreferences } from '@/stores/preferences';
import { PageLayout } from '@/components/common/PageLayout';
import { QueryTabs } from '@/components/common/QueryTabs';
import { QueryViewNotice } from '@/components/common/QueryViewNotice';
import { HostView } from '@/components/runtime/HostView';
import { HostMonitorView } from '@/components/runtime/HostMonitorView';
import { ConfigView } from '@/components/runtime/ConfigView';
import { CompositionView } from '@/components/runtime/composition/CompositionView';
import { ScriptsView } from '@/components/runtime/scripts/ScriptsView';

/** 运行时视图 */
const VIEWS = ['host', 'monitor', 'config', 'scripts', 'composition'] as const;

/** 无权访问运行时工作区时的提示 */
function PermissionNotice({ locale }: { locale: string }) {
  const t = useTranslations('forbidden');
  const runtimeT = useTranslations('runtime');
  const base = useAdminBase(locale);
  return (
    <Banner
      role="alert"
      status="warning"
      title={t('title')}
      description={t('description')}
      icon={<Icon icon={ShieldX} size="lg" />}
      collapsible={false}
      endContent={
        <Button
          label={t('home')}
          variant="secondary"
          size="sm"
          onClick={() => window.location.assign(consoleHref(base, locale, 'overview'))}
        />
      }
    >
      <HStack gap={2} vAlign="center" wrap="wrap">
        <Text type="supporting" color="secondary">
          {t('requiredPermission')}
        </Text>
        <Code>{SANDBOX_PERMISSIONS.settingsView}</Code>
        <Text type="supporting" color="secondary">
          {runtimeT('gateOr')}
        </Text>
        <Code>{SANDBOX_PERMISSIONS.hostRestart}</Code>
        <Text type="supporting" color="secondary">
          {runtimeT('gateOr')}
        </Text>
        <Code>{SANDBOX_PERMISSIONS.hostView}</Code>
      </HStack>
    </Banner>
  );
}

/** 运行时工作区属性 */
export interface RuntimeViewProps {
  /** 当前语言 */
  locale: string;
}

/** 运行时工作区 */
export function RuntimeView({ locale }: RuntimeViewProps) {
  const t = useTranslations('runtime');
  const pluginsT = useTranslations('plugins');
  const params = useQueryParams();
  const account = useSession((state) => state.account);
  const windowMode = usePreferences((state) => state.windowMode);
  const canConfig = account?.capabilities.settingsView === true;
  const canMonitor = account?.capabilities.hostView === true;
  const canHost = account?.capabilities.hostRestart === true;
  const canHostTab = canHost || account?.capabilities.pluginsView === true || account?.capabilities.healthView === true;
  const canEnter = canConfig || canMonitor || canHost;
  const defaultView = canHost ? 'host' : canConfig ? 'config' : canMonitor ? 'monitor' : 'host';
  const parsed = readQueryView(params.get('view'), VIEWS, defaultView);
  const hostBlocked = parsed.view === 'host' && !canHostTab;
  const configBlocked = parsed.view === 'config' && !canConfig;
  const scriptsBlocked = parsed.view === 'scripts' && !canConfig;
  const monitorBlocked = parsed.view === 'monitor' && !canMonitor;
  const compositionBlocked = parsed.view === 'composition' && !canMonitor;
  const view =
    hostBlocked || configBlocked || scriptsBlocked || monitorBlocked || compositionBlocked ? defaultView : parsed.view;
  const canManageScripts = account?.capabilities.settingsManage === true;
  const scripts = useFrontendScripts(view === 'scripts');
  const [scriptsCreateTick, setScriptsCreateTick] = useState(0);
  useEffect(() => {
    if (view !== 'scripts') setScriptsCreateTick(0);
  }, [view]);
  const tabs = [
    ...(canHostTab ? [{ value: 'host', label: t('hostView') }] : []),
    ...(canMonitor ? [{ value: 'monitor', label: t('monitorView') }] : []),
    ...(canConfig ? [{ value: 'config', label: t('configView') }] : []),
    ...(canConfig ? [{ value: 'scripts', label: t('scriptsView') }] : []),
    ...(canMonitor ? [{ value: 'composition', label: t('compositionView') }] : []),
  ];
  const notices = [
    parsed.unknown ? (
      <QueryViewNotice
        key="unknown"
        titleKey="common.noticeUnknownView"
        descriptionKey="common.noticeUnknownViewDescription"
      />
    ) : null,
    hostBlocked ? (
      <QueryViewNotice
        key="host"
        titleKey="runtime.hostViewForbidden"
        descriptionKey="runtime.hostViewForbiddenDescription"
      />
    ) : null,
    configBlocked ? (
      <QueryViewNotice
        key="config"
        titleKey="runtime.configViewForbidden"
        descriptionKey="runtime.configViewForbiddenDescription"
      />
    ) : null,
    scriptsBlocked ? (
      <QueryViewNotice
        key="scripts"
        titleKey="runtime.scriptsViewForbidden"
        descriptionKey="runtime.scriptsViewForbiddenDescription"
      />
    ) : null,
    monitorBlocked ? (
      <QueryViewNotice
        key="monitor"
        titleKey="runtime.monitorViewForbidden"
        descriptionKey="runtime.monitorViewForbiddenDescription"
      />
    ) : null,
    compositionBlocked ? (
      <QueryViewNotice
        key="composition"
        titleKey="runtime.compositionViewForbidden"
        descriptionKey="runtime.compositionViewForbiddenDescription"
      />
    ) : null,
  ].filter((notice) => notice !== null);
  const scriptsCount = scripts.data === undefined ? null : scripts.data.items.length;
  const scriptsFull = scriptsCount !== null && scriptsCount >= MAX_FRONTEND_SCRIPTS;
  const scriptsAction =
    view === 'scripts' && canManageScripts && scriptsCount !== null ? (
      <Button
        label={t('scripts.add')}
        variant="primary"
        icon={<Icon icon={Plus} size="sm" />}
        isDisabled={scriptsFull}
        tooltip={scriptsFull ? t('scripts.tooMany', { limit: MAX_FRONTEND_SCRIPTS }) : undefined}
        onClick={() => setScriptsCreateTick((current) => current + 1)}
      />
    ) : undefined;
  return (
    <PageLayout
      title={t('title')}
      description={view === 'composition' ? t('compositionDescription') : t('subtitle')}
      actions={
        scriptsAction ??
        (windowMode && canMonitor && view === 'monitor' ? (
          <Button
            label={pluginsT('actions.openInApp')}
            variant="primary"
            size="sm"
            icon={<Icon icon={AppWindow} size="sm" />}
            onClick={() => openRuntimeMonitorWindow(t('monitorView'))}
          />
        ) : undefined)
      }
      headerExtra={
        <VStack gap={2} width="100%">
          {tabs.length > 1 ? <QueryTabs label={t('title')} value={view} tabs={tabs} /> : null}
          {notices.length > 0 ? notices : null}
        </VStack>
      }
    >
      {!canEnter ? (
        <Section variant="transparent" padding={4}>
          <PermissionNotice locale={locale} />
        </Section>
      ) : view === 'config' ? (
        <ConfigView />
      ) : view === 'scripts' ? (
        <ScriptsView createTick={scriptsCreateTick} />
      ) : view === 'monitor' ? (
        <HostMonitorView locale={locale} />
      ) : view === 'composition' ? (
        <CompositionView />
      ) : (
        <HostView locale={locale} />
      )}
    </PageLayout>
  );
}
