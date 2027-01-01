'use client';

import { useTranslations } from 'next-intl';
import { Plus } from 'lucide-react';
import { Section } from '@astryxdesign/core/Section';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { consoleHref } from '@/lib/api/base';
import { useMasterDetail, useDesktop } from '@/lib/media';
import { useAdminBase } from '@/lib/location';
import { readQueryView } from '@/lib/query-view';
import { goToQueryUrl, useQueryParams, writeQuery } from '@/lib/query';
import { useSession } from '@/stores/session';
import { PageLayout } from '@/components/common/PageLayout';
import { CapabilityGate } from '@/components/common/CapabilityGate';
import { QueryTabs } from '@/components/common/QueryTabs';
import { QueryViewNotice } from '@/components/common/QueryViewNotice';
import { PluginsListPanel } from '@/components/plugins/PluginsListPanel';
import { PluginsWorkspaceOverview } from '@/components/plugins/PluginsWorkspaceOverview';
import { PluginDetail } from '@/components/plugins/PluginDetail';
import { PackageUploadView } from '@/components/plugins/PackageUploadView';
import { TrustedAuthorsView } from '@/components/plugins/TrustedAuthorsView';
import { PluginsAttentionView } from '@/components/plugins/PluginsAttentionView';
import { FeedSourcesView } from '@/components/plugins/FeedSourcesView';

const VIEWS = ['list', 'detail', 'install', 'upgrade', 'trusted-authors', 'attention', 'sources'] as const;

/** 插件工作区属性 */
export interface PluginsViewProps {
  /** 当前语言 */
  locale: string;
}

/** 插件工作区 */
export function PluginsView({ locale }: PluginsViewProps) {
  const t = useTranslations('plugins');
  const attentionT = useTranslations('plugins.attention');
  const params = useQueryParams();
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canView = account?.capabilities.pluginsView === true;
  const canInstall = account?.capabilities.pluginsInstall === true;
  const dualPane = useMasterDetail();
  const desktop = useDesktop();
  const parsed = readQueryView(params.get('view'), VIEWS, 'list');
  const rawId = params.get('id');
  const selectedId = rawId === null || rawId.length === 0 ? null : rawId;
  const action = params.get('action');
  const detailMissingId = parsed.view === 'detail' && selectedId === null;
  const isDetail = parsed.view === 'detail' && selectedId !== null;
  const isUpgrade = parsed.view === 'upgrade';
  const isTaskView = parsed.view === 'install' || isUpgrade;
  const isTabView =
    parsed.view === 'list' ||
    parsed.view === 'trusted-authors' ||
    parsed.view === 'attention' ||
    parsed.view === 'sources';
  const tabValue = isDetail ? 'list' : isTabView ? parsed.view : '';
  const showListPanel =
    dualPane &&
    (parsed.view === 'list' || parsed.view === 'detail' || (parsed.view === 'upgrade' && selectedId !== null));

  const select = (pluginId: string): void => {
    writeQuery((next) => {
      next.set('view', 'detail');
      next.set('id', pluginId);
      next.delete('action');
      next.delete('page');
    }, 'push');
  };

  const backToList = (): void => {
    writeQuery((next) => {
      next.set('view', 'list');
      next.delete('id');
      next.delete('action');
    }, 'push');
  };

  const tabs = [
    { value: 'list', label: t('views.list') },
    { value: 'attention', label: attentionT('title') },
    { value: 'trusted-authors', label: t('trustedAuthors') },
    { value: 'sources', label: t('sources.tab') },
  ];

  if (!canView && parsed.view === 'install') {
    return (
      <CapabilityGate capability="pluginsInstall" locale={locale}>
        <PageLayout title={t('title')} description={t('subtitle')}>
          <PackageUploadView locale={locale} kind="install" targetId={null} />
        </PageLayout>
      </CapabilityGate>
    );
  }

  if (!canView && parsed.view === 'upgrade') {
    return (
      <CapabilityGate capability="pluginsUpgrade" locale={locale}>
        <PageLayout title={t('title')} description={t('subtitle')}>
          <PackageUploadView locale={locale} kind="upgrade" targetId={selectedId} />
        </PageLayout>
      </CapabilityGate>
    );
  }

  const detail = isDetail ? (
    <PluginDetail
      key={selectedId}
      pluginId={selectedId}
      locale={locale}
      action={action}
      onActionHandled={() => {
        writeQuery((next) => next.delete('action'), 'replace');
      }}
      onBack={backToList}
    />
  ) : null;

  const installButton =
    !isTaskView && canInstall ? (
      <Button
        label={t('install')}
        variant="primary"
        icon={<Icon icon={Plus} size="sm" />}
        onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=install'))}
      />
    ) : undefined;

  const selectionHint = <PluginsWorkspaceOverview locale={locale} />;

  const content = (() => {
    if (isDetail) {
      return detail;
    }
    if (isUpgrade) {
      return (
        <CapabilityGate capability="pluginsUpgrade" locale={locale}>
          <PackageUploadView locale={locale} kind="upgrade" targetId={selectedId} />
        </CapabilityGate>
      );
    }
    switch (parsed.view) {
      case 'install':
        return (
          <CapabilityGate capability="pluginsInstall" locale={locale}>
            <PackageUploadView locale={locale} kind="install" targetId={null} />
          </CapabilityGate>
        );
      case 'trusted-authors':
        return <TrustedAuthorsView />;
      case 'attention':
        return <PluginsAttentionView locale={locale} />;
      case 'sources':
        return <FeedSourcesView />;
      default:
        if (dualPane) return selectionHint;
        return <PluginsListPanel onSelect={select} />;
    }
  })();

  return (
    <CapabilityGate capability="pluginsView" locale={locale}>
      <PageLayout
        title={t('title')}
        description={t('subtitle')}
        actions={desktop && !isTaskView && canInstall ? installButton : undefined}
        start={
          showListPanel ? <PluginsListPanel variant="panel" selectedId={selectedId} onSelect={select} /> : undefined
        }
        headerExtra={
          <VStack gap={2} width="100%">
            <HStack width="100%" justify="between" vAlign="center" wrap="wrap" gap={2}>
              <QueryTabs label={t('title')} value={tabValue} tabs={tabs} />
              {!desktop && !isTaskView ? installButton : null}
            </HStack>
            {parsed.unknown ? (
              <QueryViewNotice
                titleKey="common.noticeUnknownView"
                descriptionKey="common.noticeUnknownViewDescription"
              />
            ) : null}
            {detailMissingId ? (
              <QueryViewNotice
                titleKey="plugins.noticeDetailIdMissing"
                descriptionKey="plugins.noticeDetailIdMissingDescription"
              />
            ) : null}
          </VStack>
        }
      >
        {!dualPane && parsed.view === 'list' ? (
          <Section variant="transparent" padding={4}>
            {content}
          </Section>
        ) : (
          content
        )}
      </PageLayout>
    </CapabilityGate>
  );
}
