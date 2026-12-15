'use client';

import { useTranslations } from 'next-intl';
import { AppWindow, ArrowRight, Plus } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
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
            <Button label={pluginsT('actions.viewDetail')} variant="ghost" size="sm" onClick={onViewDetails} />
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

/** 应用总览 */
export function AppsOverview({ apps, canInstall, onOpenApp, onViewDetails, onInstall }: AppsOverviewProps) {
  const t = useTranslations('apps');

  return (
    <PageLayout
      title={t('homeTitle')}
      description={t('homeDescription')}
      isContentScrollable
      actions={
        canInstall && apps.length > 0 ? (
          <Button
            label={t('installTitle')}
            variant="secondary"
            icon={<Icon icon={Plus} size="sm" />}
            onClick={onInstall}
          />
        ) : undefined
      }
    >
      <PageSection title={t('entriesTitle')} description={t('entriesDescription')} count={apps.length}>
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
        ) : (
          <Grid columns={{ minWidth: 320, max: 3, repeat: 'fill' }} gap={3} align="stretch">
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
    </PageLayout>
  );
}
