'use client';

import { useTranslations } from 'next-intl';
import { ArrowLeft, Plus } from 'lucide-react';
import { LayoutPanel } from '@astryxdesign/core/Layout';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { consoleHref } from '@/lib/api/base';
import { useDesktop } from '@/lib/media';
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
import { AuditsView } from '@/components/plugins/AuditsView';
import { PluginsAttentionView } from '@/components/plugins/PluginsAttentionView';

const VIEWS = ['list', 'detail', 'install', 'upgrade', 'trusted-authors', 'audits', 'attention'] as const;

/** 插件工作区属性。 */
export interface PluginsViewProps {
  /** 当前语言。 */
  locale: string;
}

/**
 * 插件工作区
 *
 * 列表是默认视图，安装、受信作者与待处理是三个同级视图，插件详情从列表进入。
 * 页头右侧是安装主操作与视图切换，详情页另有返回列表入口。
 */
export function PluginsView({ locale }: PluginsViewProps) {
  const t = useTranslations('plugins');
  const attentionT = useTranslations('plugins.attention');
  const params = useQueryParams();
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canInstall = account?.capabilities.pluginsInstall === true;
  const canView = account?.capabilities.pluginsView === true;
  const desktop = useDesktop();
  const parsed = readQueryView(params.get('view'), VIEWS, 'list');
  const selectedId = params.get('id');
  const action = params.get('action');
  const detailMissingId = parsed.view === 'detail' && selectedId === null;
  const isDetail = parsed.view === 'detail' && selectedId !== null;
  const isUpgrade = parsed.view === 'upgrade';
  // 桌面端整个插件工作区固定双栏：左栏列表常驻，任务页不再挤压布局产生跳动。
  const dualPane = desktop;
  const isTaskView = parsed.view === 'install' || isUpgrade;
  const isTabView = parsed.view === 'list' || parsed.view === 'trusted-authors' || parsed.view === 'audits' || parsed.view === 'attention';
  const tabValue = isDetail ? 'list' : isTabView ? parsed.view : '';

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
    { value: 'trusted-authors', label: t('trustedAuthors') },
    // 审计只对具备 plugins.view 的账号可见；无权限时不渲染数据。
    ...(canView ? [{ value: 'audits', label: t('audits.title') }] : []),
    { value: 'attention', label: attentionT('title') }
  ];

  const detail = isDetail ? (
    <PluginDetail
      key={selectedId}
      pluginId={selectedId}
      locale={locale}
      action={action}
      onActionHandled={() => { writeQuery((next) => next.delete('action'), 'replace'); }}
    />
  ) : null;

  const selectionHint = <PluginsWorkspaceOverview locale={locale} />;

  const content = (() => {
    if (isDetail) {
      return (
        <VStack gap={4} width="100%">
          <HStack>
            <Button
              label={t('backToList')}
              variant="ghost"
              size="sm"
              icon={<Icon icon={ArrowLeft} size="sm" />}
              onClick={backToList}
            />
          </HStack>
          {detail}
        </VStack>
      );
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
      case 'audits':
        return <AuditsView locale={locale} />;
      case 'attention':
        return <PluginsAttentionView locale={locale} />;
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
        start={dualPane ? (
          <LayoutPanel width={360} padding={4} hasDivider isScrollable label={t('title')}>
            <PluginsListPanel variant="panel" selectedId={selectedId} onSelect={select} />
          </LayoutPanel>
        ) : undefined}
        contentPadding={dualPane ? 3 : undefined}
        actions={(
          <HStack gap={2} vAlign="center">
            {!isTaskView && canInstall ? (
              <Button
                label={t('install')}
                variant="primary"
                icon={<Icon icon={Plus} size="sm" />}
                onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=install'))}
              />
            ) : null}
            <QueryTabs label={t('title')} value={tabValue} tabs={tabs} />
          </HStack>
        )}
        headerExtra={
          parsed.unknown || detailMissingId ? (
            <VStack gap={2} width="100%">
              {parsed.unknown ? (
                <QueryViewNotice titleKey="common.noticeUnknownView" descriptionKey="common.noticeUnknownViewDescription" />
              ) : null}
              {detailMissingId ? (
                <QueryViewNotice titleKey="plugins.noticeDetailIdMissing" descriptionKey="plugins.noticeDetailIdMissingDescription" />
              ) : null}
            </VStack>
          ) : undefined
        }
      >
        {content}
      </PageLayout>
    </CapabilityGate>
  );
}
