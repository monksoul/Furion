'use client';

import { useMemo, useState } from 'react';
import { useTranslations } from 'next-intl';
import { AppWindow, ArrowRight, Eye, LayoutGrid, List, Plus, Search } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { ClickableCard } from '@astryxdesign/core/ClickableCard';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { Skeleton } from '@astryxdesign/core/Skeleton';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { ToggleButton, ToggleButtonGroup } from '@astryxdesign/core/ToggleButton';
import { VStack } from '@astryxdesign/core/VStack';
import { usePluginDetail } from '@/lib/api/hooks';
import type { PluginApp } from '@/lib/apps';
import { PageLayout } from '@/components/common/PageLayout';
import { PageSection } from '@/components/common/PageSection';
import { StatusLabel } from '@/components/common/StatusLabel';
import { PluginIcon } from '@/components/plugins/PluginRowItem';
import { usePreferences } from '@/stores/preferences';

/** 应用总览属性 */
export interface AppsOverviewProps {
  /** 可用应用 */
  apps: readonly PluginApp[];
  /** 是否可安装插件 */
  canInstall: boolean;
  /** 打开应用 */
  onOpenApp: (pluginId: string) => void;
  /** 打开应用对应插件详情 */
  onViewDetails: (pluginId: string) => void;
  /** 打开插件安装视图 */
  onInstall: () => void;
}

/** 应用入口卡片属性 */
interface AppEntryCardProps {
  /** 当前应用 */
  app: PluginApp;
  /** 打开应用 */
  onOpen: () => void;
  /** 查看插件详情 */
  onViewDetails: () => void;
}

/** 应用入口卡片 */
function AppEntryCard({ app, onOpen, onViewDetails }: AppEntryCardProps) {
  const t = useTranslations('apps');
  const pluginsT = useTranslations('plugins');
  const detail = usePluginDetail(app.pluginId);
  const description = detail.data?.about.description ?? null;
  return (
    <Card padding={4}>
      <VStack gap={4} height="100%" justify="between">
        <VStack gap={3}>
          <HStack gap={3} vAlign="center">
            <PluginIcon iconUrl={app.iconUrl} size={40} />
            <VStack gap={0.5}>
              <Heading level={3} maxLines={1}>
                {app.name}
              </Heading>
              <HStack gap={2} vAlign="center" wrap="wrap">
                <StatusLabel label={pluginsT('enabled')} tone="success" />
                <Text type="supporting" color="secondary">
                  {t('versionLabel', { version: app.version })}
                </Text>
              </HStack>
            </VStack>
          </HStack>
          {description !== null ? (
            <Text color="secondary" maxLines={2}>
              {description}
            </Text>
          ) : detail.isLoading ? (
            <Skeleton width="80%" height={16} />
          ) : (
            <Text type="supporting" color="secondary">
              {t('noDescription')}
            </Text>
          )}
        </VStack>
        <VStack gap={2}>
          <Text type="supporting" color="secondary" maxLines={1}>
            {app.pluginId}
          </Text>
          <HStack gap={2} vAlign="center" justify="between" wrap="wrap" width="100%">
            <Button
              label={pluginsT('actions.viewDetail')}
              variant="ghost"
              size="sm"
              icon={<Icon icon={Eye} size="sm" />}
              onClick={onViewDetails}
            />
            <Button
              label={t('openApp')}
              aria-label={t('openAppFor', { name: app.name })}
              variant="secondary"
              size="sm"
              endContent={<Icon icon={ArrowRight} size="sm" />}
              onClick={onOpen}
            />
          </HStack>
        </VStack>
      </VStack>
    </Card>
  );
}

/** 简洁应用卡片属性 */
interface AppCompactCardProps {
  /** 当前应用 */
  app: PluginApp;
  /** 打开应用 */
  onOpen: () => void;
}

/** 简洁应用卡片 */
function AppCompactCard({ app, onOpen }: AppCompactCardProps) {
  const t = useTranslations('apps');
  return (
    <ClickableCard label={t('openAppFor', { name: app.name })} onClick={onOpen} padding={3}>
      <HStack gap={3} vAlign="center">
        <PluginIcon iconUrl={app.iconUrl} size={40} />
        <Heading level={3} maxLines={1}>
          {app.name}
        </Heading>
      </HStack>
    </ClickableCard>
  );
}

/** 按名称、插件标识或版本筛选应用 */
function filterApps(apps: readonly PluginApp[], query: string): PluginApp[] {
  const keyword = query.trim().toLocaleLowerCase();
  if (keyword.length === 0) return [...apps];
  return apps.filter((app) =>
    [app.name, app.pluginId, app.version].some((value) => value.toLocaleLowerCase().includes(keyword)),
  );
}

/** 应用总览 */
export function AppsOverview({ apps, canInstall, onOpenApp, onViewDetails, onInstall }: AppsOverviewProps) {
  const t = useTranslations('apps');
  const [query, setQuery] = useState('');
  const appsView = usePreferences((state) => state.appsView);
  const setAppsView = usePreferences((state) => state.setAppsView);
  const visibleApps = useMemo(() => filterApps(apps, query), [apps, query]);

  return (
    <PageLayout
      title={t('homeTitle')}
      description={t('homeDescription')}
      isContentScrollable
      actions={
        canInstall && apps.length > 0 ? (
          <Button
            label={t('installTitle')}
            variant="primary"
            icon={<Icon icon={Plus} size="sm" />}
            onClick={onInstall}
          />
        ) : undefined
      }
    >
      <PageSection
        title={t('entriesTitle')}
        description={t('entriesDescription')}
        count={visibleApps.length}
        action={
          apps.length > 0 ? (
            <HStack gap={2} vAlign="center" wrap="wrap">
              <TextInput
                type="search"
                label={t('searchLabel')}
                isLabelHidden
                placeholder={t('searchPlaceholder')}
                value={query}
                onChange={setQuery}
                hasClear
                startIcon={<Icon icon={Search} size="sm" color="secondary" />}
                width={240}
              />
              <ToggleButtonGroup
                label={t('viewModeLabel')}
                value={appsView}
                onChange={(value) => {
                  if (value === 'grid' || value === 'compact') setAppsView(value);
                }}
              >
                <ToggleButton
                  value="grid"
                  label={t('viewModeGrid')}
                  tooltip={t('viewModeGrid')}
                  icon={<Icon icon={LayoutGrid} size="sm" />}
                  isIconOnly
                />
                <ToggleButton
                  value="compact"
                  label={t('viewModeCompact')}
                  tooltip={t('viewModeCompact')}
                  icon={<Icon icon={List} size="sm" />}
                  isIconOnly
                />
              </ToggleButtonGroup>
            </HStack>
          ) : undefined
        }
      >
        {apps.length === 0 ? (
          <EmptyState
            title={t('noAppsTitle')}
            description={t('noAppsDescription')}
            icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
            actions={
              canInstall ? <Button label={t('installTitle')} variant="primary" onClick={onInstall} /> : undefined
            }
            isCompact
          />
        ) : visibleApps.length === 0 ? (
          <EmptyState
            title={t('noSearchResultsTitle')}
            description={t('noSearchResultsDescription')}
            icon={<Icon icon={Search} size="lg" color="secondary" />}
            actions={<Button label={t('clearSearch')} variant="secondary" onClick={() => setQuery('')} />}
            isCompact
          />
        ) : appsView === 'compact' ? (
          <Grid columns={{ minWidth: 200, max: 6, repeat: 'fill' }} gap={2} align="stretch">
            {visibleApps.map((app) => (
              <AppCompactCard key={app.pluginId} app={app} onOpen={() => onOpenApp(app.pluginId)} />
            ))}
          </Grid>
        ) : (
          <Grid columns={{ minWidth: 320, max: 3, repeat: 'fill' }} gap={3} align="stretch">
            {visibleApps.map((app) => (
              <AppEntryCard
                key={app.pluginId}
                app={app}
                onOpen={() => onOpenApp(app.pluginId)}
                onViewDetails={() => onViewDetails(app.pluginId)}
              />
            ))}
          </Grid>
        )}
      </PageSection>
    </PageLayout>
  );
}
