'use client';

import { useTranslations } from 'next-intl';
import { AppWindow, ArrowRight, LayoutGrid } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Skeleton } from '@astryxdesign/core/Skeleton';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { usePluginDetail } from '@/lib/api/hooks';
import type { PluginApp } from '@/lib/apps';
import { PageLayout } from '@/components/common/PageLayout';
import { PageSection } from '@/components/common/PageSection';
import { StatusLabel } from '@/components/common/StatusLabel';
import { PluginIcon } from '@/components/plugins/PluginRowItem';

/** 应用总览属性 */
export interface AppsOverviewProps {
  /** 可用应用 */
  apps: readonly PluginApp[];
  /** 打开应用 */
  onOpenApp: (pluginId: string) => void;
  /** 打开应用对应插件详情 */
  onViewDetails: (pluginId: string) => void;
  /** 打开插件工作区 */
  onOpenPlugins: () => void;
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
      <VStack gap={3}>
        <HStack gap={3} vAlign="center">
          <PluginIcon iconUrl={app.iconUrl} size={40} />
          <VStack gap={0.5}>
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Heading level={3}>{app.name}</Heading>
              <StatusLabel label={pluginsT('enabled')} tone="success" />
            </HStack>
            <Text type="supporting" color="secondary" maxLines={1}>
              {app.pluginId}
            </Text>
          </VStack>
        </HStack>
        {description !== null ? (
          <Text type="body" color="secondary" maxLines={3}>
            {description}
          </Text>
        ) : detail.isLoading ? (
          <Skeleton width="80%" height={16} />
        ) : (
          <Text type="supporting" color="secondary">
            {t('noDescription')}
          </Text>
        )}
        <HStack gap={3} vAlign="center" justify="between" wrap="wrap">
          <Text type="supporting" color="secondary">
            {t('versionLabel', { version: app.version })}
          </Text>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Button label={pluginsT('actions.viewDetail')} variant="ghost" size="sm" onClick={onViewDetails} />
            <Button label={t('openApp')} variant="secondary" size="sm" onClick={onOpen} />
          </HStack>
        </HStack>
      </VStack>
    </Card>
  );
}

/** 应用总览 */
export function AppsOverview({ apps, onOpenApp, onViewDetails, onOpenPlugins }: AppsOverviewProps) {
  const t = useTranslations('apps');
  const common = useTranslations('common');

  return (
    <PageLayout title={t('homeTitle')} description={t('homeDescription')} isContentScrollable>
      <VStack gap={0}>
        <PageSection title={t('entriesTitle')} description={t('entriesDescription')} count={apps.length}>
          {apps.length === 0 ? (
            <EmptyState
              title={t('noAppsTitle')}
              description={t('noAppsDescription')}
              icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
              isCompact
            />
          ) : (
            <Grid columns={{ minWidth: 360, max: 2, repeat: 'fill' }} gap={4}>
              {apps.map((app) => (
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

        <PageSection title={t('workspaceTitle')} description={t('workspaceDescription')}>
          <List hasDividers density="compact">
            <ListItem
              startContent={<Icon icon={LayoutGrid} size="sm" color="accent" />}
              label={common('openPlugins')}
              description={t('workspaceActionDescription')}
              endContent={<Icon icon={ArrowRight} size="sm" color="secondary" />}
              onClick={onOpenPlugins}
            />
          </List>
        </PageSection>
      </VStack>
    </PageLayout>
  );
}
